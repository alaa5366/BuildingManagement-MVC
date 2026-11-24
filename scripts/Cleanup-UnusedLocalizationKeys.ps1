[CmdletBinding()]
param(
    [string]$ServerInstance = "(localdb)\MSSQLLocalDB",
    [string]$ProjectPath = "D:\Projects\BuildingManagement-MVC",
    [string[]]$Database = @(
        "BuildingManagement_RestoreTest",
        "BuildingManagement_DeepQA_20261120",
        "BM_QA_MFA_20261121"
    ),
    [string]$BackupDirectory = "D:\SQLBackups\LocalizationCleanup",
    [switch]$Apply
)

# SAFETY: This utility is intentionally fail-closed. It only targets the three
# explicitly approved QA databases. Production databases are never accepted.
# Static source scanning cannot prove that a key is unused when dynamic
# localization lookups exist. In that case -Apply is blocked.
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$allowedDatabases = @(
    "BuildingManagement_RestoreTest",
    "BuildingManagement_DeepQA_20261120",
    "BM_QA_MFA_20261121"
)
$invalidDatabases = @($Database | Where-Object { $allowedDatabases -cnotcontains $_ })
if ($invalidDatabases.Count -gt 0) {
    throw "Safety stop: only the three approved QA databases are allowed. Rejected: $($invalidDatabases -join ', ')"
}

function Write-Info([string]$Message) { Write-Host "[INFO] $Message" -ForegroundColor Cyan }
function Write-Warn([string]$Message) { Write-Host "[WARN] $Message" -ForegroundColor Yellow }
function Write-Ok([string]$Message) { Write-Host "[ OK ] $Message" -ForegroundColor Green }

function New-SqlConnection([string]$DbName) {
    $builder = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
    $builder["Data Source"] = $ServerInstance
    $builder["Initial Catalog"] = $DbName
    $builder["Integrated Security"] = $true
    $builder["Application Name"] = "BuildingManagement Localization Cleanup"
    $builder["Connect Timeout"] = 20
    return New-Object System.Data.SqlClient.SqlConnection($builder.ConnectionString)
}

function Invoke-DbQuery([System.Data.SqlClient.SqlConnection]$Connection, [string]$Sql) {
    $cmd = $Connection.CreateCommand()
    $cmd.CommandText = $Sql
    $cmd.CommandTimeout = 120
    $adapter = New-Object System.Data.SqlClient.SqlDataAdapter($cmd)
    $table = New-Object System.Data.DataTable
    [void]$adapter.Fill($table)
    $cmd.Dispose()
    return ,$table
}

function Invoke-DbNonQuery([System.Data.SqlClient.SqlConnection]$Connection, [string]$Sql) {
    $cmd = $Connection.CreateCommand()
    $cmd.CommandText = $Sql
    $cmd.CommandTimeout = 0
    $result = $cmd.ExecuteNonQuery()
    $cmd.Dispose()
    return $result
}

if (-not (Test-Path -LiteralPath $ProjectPath -PathType Container)) {
    throw "Project path not found: $ProjectPath"
}

$ProjectPath = (Resolve-Path -LiteralPath $ProjectPath).Path
$ReportDirectory = Join-Path $ProjectPath "artifacts\localization-cleanup"
New-Item -ItemType Directory -Path $ReportDirectory -Force | Out-Null

Write-Info "Project: $ProjectPath"
Write-Info "SQL Server: $ServerInstance"
Write-Info "Databases: $($Database -join ', ')"
Write-Info "Mode: $(if ($Apply) { 'APPLY (deletion enabled)' } else { 'REPORT ONLY (no changes)' })"

# Include application source files but deliberately exclude .resx definitions:
# a key's existence in a resource file is not evidence that code consumes it.
# Dynamic lookups are detected below and disable all automatic deletion.
$excludedDirectories = @('\.git\', '\bin\', '\obj\', '\node_modules\', '\packages\', '\artifacts\')
$extensions = @('.cs','.cshtml','.razor','.js','.ts','.tsx','.jsx','.html','.sql','.ps1','.json','.xml','.config','.csproj','.md')
$sourceFiles = Get-ChildItem -LiteralPath $ProjectPath -Recurse -File |
    Where-Object {
        $full = $_.FullName
        ($extensions -contains $_.Extension.ToLowerInvariant()) -and
        ($full -notmatch '\\Resources\\Shared(?:\.[a-z]{2}(?:-[A-Za-z]{2})?)?\.resx$') -and
        -not ($excludedDirectories | Where-Object { $full.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
    }

$sourceContents = @()
foreach ($file in $sourceFiles) {
    try {
        $content = [System.IO.File]::ReadAllText($file.FullName)
        $sourceContents += [pscustomobject]@{ Path = $file.FullName; Content = $content }
    }
    catch {
        Write-Warn "Could not read source file: $($file.FullName)"
    }
}

$dynamicLookupFiles = @(
    $sourceContents | Where-Object {
        $_.Content -match '(?is)\bLoc\s*\.\s*(?:T|Js|JsonDict)\s*\(\s*(?!["''])'
    } | ForEach-Object { $_.Path }
) | Select-Object -Unique

if ($dynamicLookupFiles.Count -gt 0) {
    Write-Warn "Dynamic localization lookup detected. Automatic deletion will be blocked for safety."
    $dynamicLookupFiles | ForEach-Object { Write-Warn "Dynamic lookup: $_" }
}

$allDbReports = @()
foreach ($dbName in $Database) {
    Write-Info "Inspecting database: $dbName"
    $connection = New-SqlConnection $dbName
    try {
        $connection.Open()
        $schema = Invoke-DbQuery $connection @"
SELECT
    CASE WHEN OBJECT_ID(N'dbo.TranslationEntries', N'U') IS NOT NULL THEN 1 ELSE 0 END AS HasEntries,
    CASE WHEN OBJECT_ID(N'dbo.TranslationValues', N'U') IS NOT NULL THEN 1 ELSE 0 END AS HasValues,
    CASE WHEN EXISTS (
        SELECT 1 FROM sys.foreign_keys
        WHERE parent_object_id = OBJECT_ID(N'dbo.TranslationValues')
          AND referenced_object_id = OBJECT_ID(N'dbo.TranslationEntries')
          AND delete_referential_action_desc = N'CASCADE'
    ) THEN 1 ELSE 0 END AS HasCascadeDelete;
"@
        if (-not $schema.Rows[0].HasEntries -or -not $schema.Rows[0].HasValues) {
            throw "Localization tables are missing in database '$dbName'."
        }
        if (-not $schema.Rows[0].HasCascadeDelete) {
            throw "Expected cascade FK from TranslationValues to TranslationEntries was not found in '$dbName'. Refusing cleanup."
        }

        $entries = Invoke-DbQuery $connection @"
SELECT [Key], Category, SourceGroup, Description, IsArchived
FROM dbo.TranslationEntries ORDER BY [Key];
"@
        $values = Invoke-DbQuery $connection @"
SELECT [Key], CultureCode, Value
FROM dbo.TranslationValues ORDER BY [Key], CultureCode;
"@

        $candidateRows = @()
        foreach ($entry in $entries.Rows) {
            $key = [string]$entry.Key
            if ([string]::IsNullOrWhiteSpace($key)) { continue }
            $escaped = [regex]::Escape($key)
            $hits = @()
            foreach ($source in $sourceContents) {
                if ([regex]::IsMatch($source.Content, "(?<![\p{L}\p{N}_])$escaped(?![\p{L}\p{N}_])")) {
                    $hits += $source.Path
                }
            }
            if ($hits.Count -eq 0) {
                $candidateRows += [pscustomobject]@{
                    Database = $dbName
                    Key = $key
                    Category = [string]$entry.Category
                    SourceGroup = [string]$entry.SourceGroup
                    IsArchived = [bool]$entry.IsArchived
                    TranslationValueRows = @($values.Rows | Where-Object { [string]$_.Key -ceq $key }).Count
                    SourceReferences = 0
                    Decision = if ($dynamicLookupFiles.Count -gt 0) { "REVIEW_DYNAMIC_LOOKUP" } else { "CANDIDATE_REQUIRES_REVIEW" }
                }
            }
        }
        $allDbReports += [pscustomobject]@{
            Database = $dbName
            TranslationEntries = $entries.Rows.Count
            TranslationValues = $values.Rows.Count
            CandidateCount = $candidateRows.Count
            Candidates = $candidateRows
        }
        Write-Ok "$dbName : $($entries.Rows.Count) keys, $($values.Rows.Count) translation values, $($candidateRows.Count) possible orphan keys."
    }
    finally {
        if ($connection.State -ne [System.Data.ConnectionState]::Closed) { $connection.Close() }
        $connection.Dispose()
    }
}

$flatCandidates = @($allDbReports | ForEach-Object { $_.Candidates })
$report = [pscustomobject]@{
    GeneratedAt = (Get-Date).ToString("o")
    ServerInstance = $ServerInstance
    ProjectPath = $ProjectPath
    Databases = $allDbReports
    DynamicLookupFiles = $dynamicLookupFiles
    Note = "Candidates are not automatically safe to delete. Static analysis cannot prove the absence of reflection, generated keys, database-driven keys, or external consumers."
}
$jsonPath = Join-Path $ReportDirectory "localization-cleanup-report.json"
$csvPath = Join-Path $ReportDirectory "localization-cleanup-candidates.csv"
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $jsonPath -Encoding UTF8
if ($flatCandidates.Count -gt 0) {
    $flatCandidates | Export-Csv -LiteralPath $csvPath -NoTypeInformation -Encoding UTF8
} else {
    "Database,Key,Category,SourceGroup,IsArchived,TranslationValueRows,SourceReferences,Decision" |
        Set-Content -LiteralPath $csvPath -Encoding UTF8
}
Write-Ok "Reports created:"
Write-Host "  $jsonPath"
Write-Host "  $csvPath"

if (-not $Apply) {
    Write-Warn "REPORT ONLY: no database records were changed."
    return
}
if ($dynamicLookupFiles.Count -gt 0) {
    throw "Deletion blocked: dynamic localization lookups exist. Resolve all dynamic lookup paths before deleting anything."
}
if ($flatCandidates.Count -eq 0) {
    Write-Ok "No possible orphan keys found. Nothing to delete."
    return
}
if (-not (Test-Path -LiteralPath $BackupDirectory -PathType Container)) {
    New-Item -ItemType Directory -Path $BackupDirectory -Force | Out-Null
}
$confirmation = Read-Host "Type DELETE-UNUSED-LOCALIZATION-KEYS to continue"
if ($confirmation -cne "DELETE-UNUSED-LOCALIZATION-KEYS") {
    Write-Warn "Confirmation did not match. No changes were made."
    return
}

# All QA database backups must succeed before any deletion starts.
$backupFiles = @{}
foreach ($dbReport in $allDbReports) {
    if ($dbReport.CandidateCount -eq 0) { continue }
    $dbName = $dbReport.Database
    $connection = New-SqlConnection $dbName
    try {
        $connection.Open()
        $safeDbName = $dbName -replace '[^A-Za-z0-9_.-]', '_'
        $backupFile = Join-Path $BackupDirectory ("{0}_before_localization_cleanup_{1}.bak" -f $safeDbName, (Get-Date -Format "yyyyMMdd_HHmmss_fff"))
        $backupSqlPath = $backupFile.Replace("'", "''")
        Write-Info "Backing up $dbName to SQL Server path: $backupFile"
        [void](Invoke-DbNonQuery $connection "BACKUP DATABASE [$($dbName.Replace(']', ']]'))] TO DISK = N'$backupSqlPath' WITH COPY_ONLY, CHECKSUM, INIT, STATS = 5;")
        $backupFiles[$dbName] = $backupFile
        Write-Ok "Backup completed: $backupFile"
    }
    finally {
        if ($connection.State -ne [System.Data.ConnectionState]::Closed) { $connection.Close() }
        $connection.Dispose()
    }
}

foreach ($dbReport in $allDbReports) {
    if ($dbReport.CandidateCount -eq 0) { continue }
    $dbName = $dbReport.Database
    $connection = New-SqlConnection $dbName
    try {
        $connection.Open()
        $transaction = $connection.BeginTransaction()
        try {
            $deletedKeys = 0
            foreach ($candidate in $dbReport.Candidates) {
                $key = [string]$candidate.Key
                $escaped = [regex]::Escape($key)
                $stillReferenced = $false
                foreach ($source in $sourceContents) {
                    if ([regex]::IsMatch($source.Content, "(?<![\p{L}\p{N}_])$escaped(?![\p{L}\p{N}_])")) {
                        $stillReferenced = $true
                        break
                    }
                }
                if ($stillReferenced) { continue }
                $cmd = $connection.CreateCommand()
                $cmd.Transaction = $transaction
                $cmd.CommandText = "DELETE FROM dbo.TranslationEntries WHERE [Key] = @key;"
                $parameter = $cmd.Parameters.Add("@key", [System.Data.SqlDbType]::NVarChar, 200)
                $parameter.Value = $key
                $affected = $cmd.ExecuteNonQuery()
                $cmd.Dispose()
                if ($affected -gt 0) { $deletedKeys += $affected }
            }
            $transaction.Commit()
            Write-Ok "$dbName : deleted $deletedKeys TranslationEntries. Backup: $($backupFiles[$dbName])"
        }
        catch {
            $transaction.Rollback()
            throw "Deletion transaction rolled back for $dbName : $($_.Exception.Message)"
        }
    }
    finally {
        if ($connection.State -ne [System.Data.ConnectionState]::Closed) { $connection.Close() }
        $connection.Dispose()
    }
}
Write-Ok "Cleanup run completed. Re-run without -Apply to generate a fresh post-cleanup report."
