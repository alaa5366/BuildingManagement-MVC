<#
.SYNOPSIS
Checks EF Core migration hygiene: unique timestamp prefixes, a current-version model snapshot
and no pending model changes.
#>
param(
    [string]$MigrationsPath = 'Migrations',
    [string]$SnapshotPath = 'Migrations\AppDbContextModelSnapshot.cs',
    [string]$ExpectedProductVersion = '10.0.0'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $MigrationsPath)) { throw "Migrations folder not found: $MigrationsPath" }
if (-not (Test-Path $SnapshotPath)) { throw "Model snapshot not found: $SnapshotPath" }

$snapshot = Get-Content $SnapshotPath -Raw
if ($snapshot -notmatch 'HasAnnotation\("ProductVersion", "([^"]+)"\)') {
    throw 'Model snapshot does not declare a ProductVersion.'
}
$actualVersion = $Matches[1]
if ($actualVersion -ne $ExpectedProductVersion) {
    throw "Model snapshot ProductVersion is $actualVersion, expected $ExpectedProductVersion. Regenerate it with the current dotnet-ef toolchain."
}

$migrationFiles = Get-ChildItem -Path $MigrationsPath -Filter '*.cs' |
    Where-Object { $_.Name -notlike '*.Designer.cs' -and $_.Name -ne 'AppDbContextModelSnapshot.cs' }
$timestamps = @{}
$offenders = @()

# These timestamp collisions are legacy migration IDs already referenced by
# production migration-history/preflight scripts. Renaming them would change
# EF migration IDs and can cause already-applied migrations to run again.
# Keep this allowlist exact: new migrations must use unique timestamps.
$legacyDuplicateTimestamps = @{
    '20261119190000' = @(
        '20261119190000_Phase19_UserPermissionEvidence.cs',
        '20261119190000_Phase19_RuntimeCutoverIndexes.cs'
    )
    '20261120010000' = @(
        '20261120010000_Phase21_DepositSubmissionEvidence.cs',
        '20261120010000_Phase22_AuditCorrelationIndex.cs',
        '20261120010000_Phase22_TargetPollDefinitions.cs',
        '20261120010000_Phase56_ResidentPhoneCorrectionRequests.cs'
    )
    '20261120140000' = @(
        '20261120140000_Phase25_LegacyPermissionCatalogCompatibility.cs',
        '20261120140000_Phase25_PollEligibilityUniqueness.cs'
    )
}
foreach ($file in $migrationFiles) {
    if ($file.Name -notmatch '^(\d{14})_') {
        $offenders += "$($file.Name): missing 14-digit timestamp prefix"
        continue
    }
    $stamp = $Matches[1]
    if ($timestamps.ContainsKey($stamp)) {
        $allowedFiles = $legacyDuplicateTimestamps[$stamp]
        if (-not $allowedFiles -or $file.Name -notin $allowedFiles -or $timestamps[$stamp] -notin $allowedFiles) {
            $offenders += "$($file.Name): duplicate timestamp prefix with $($timestamps[$stamp])"
        }
    } else {
        $timestamps[$stamp] = $file.Name
        if ($legacyDuplicateTimestamps.ContainsKey($stamp) -and $file.Name -notin $legacyDuplicateTimestamps[$stamp]) {
            $offenders += "$($file.Name): timestamp $stamp is reserved for existing legacy migrations"
        }
    }
}
if ($offenders.Count -gt 0) {
    throw "Migration timestamp problems:`n$($offenders -join "`n")"
}

# dotnet-ef is installed as a global tool in CI; ensure its folder is on PATH.
$globalTools = Join-Path $env:USERPROFILE '.dotnet\tools'
if (Test-Path $globalTools) { $env:PATH = "$globalTools;$env:PATH" }

# Design-time values are placeholders: no database connection is made by has-pending-model-changes.
$env:ConnectionStrings__Default = if ($env:ConnectionStrings__Default) { $env:ConnectionStrings__Default } else { 'Server=localhost;Database=EFDesignTime;Trusted_Connection=True;TrustServerCertificate=True' }
$env:Encryption__SecretKey = if ($env:Encryption__SecretKey) { $env:Encryption__SecretKey } else { 'design-time-only-secret-key-0123456789' }
$env:DataProtection__KeysPath = if ($env:DataProtection__KeysPath) { $env:DataProtection__KeysPath } else { Join-Path $env:TEMP 'ef-design-time-keys' }
$env:Qr__SecretKey = if ($env:Qr__SecretKey) { $env:Qr__SecretKey } else { 'design-time-qr-secret-0123456789' }
$env:Jwt__SigningKey = if ($env:Jwt__SigningKey) { $env:Jwt__SigningKey } else { 'design-time-jwt-signing-key-only-0123456789' }

# Restore project dependencies before EF design-time commands. The migration
# check runs before the build step on Windows, so project.assets.json does not
# exist yet on a clean runner.
dotnet restore BuildingManagementMVC.csproj
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE" }

# The repository uses a local dotnet-ef tool manifest. Restore it before
# invoking "dotnet ef"; a global installation alone does not satisfy the
# local tool resolver on clean Windows runners.
dotnet tool restore
if ($LASTEXITCODE -ne 0) { throw "dotnet tool restore failed with exit code $LASTEXITCODE" }

# Build explicitly so Windows CI prints the underlying compiler diagnostics instead of EF's generic 'Build failed' message.
dotnet build BuildingManagementMVC.csproj --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed before EF migration check with exit code $LASTEXITCODE" }

# Reuse the successful build; avoid hiding compiler output behind EF's design-time build wrapper.
dotnet ef migrations has-pending-model-changes --no-build --project BuildingManagementMVC.csproj --startup-project BuildingManagementMVC.csproj
if ($LASTEXITCODE -ne 0) { throw "dotnet ef migrations has-pending-model-changes failed with exit code $LASTEXITCODE" }

"Migration checks passed: $($migrationFiles.Count) migrations, ProductVersion $actualVersion."
