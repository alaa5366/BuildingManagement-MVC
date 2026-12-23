<#
  Creates a source-only ZIP of the BuildingManagement project.
  Includes source code, project definitions, tests, localization resources,
  required static assets and OCR language data.
  Excludes build output, repository metadata, backups, logs, secrets,
  deployment profiles, helper scripts, reference documentation, generated
  packages and user files.

  Run from the project root:
    Set-ExecutionPolicy -ExecutionPolicy Bypass -Scope Process
    .\scripts\tools\make-clean-zip.ps1 BuildingManagement-clean.zip
    .\scripts\tools\make-clean-zip.ps1 BuildingManagement-csharp.zip -OnlyCSharp

  A bare output filename is placed beside the project folder.
  -OnlyCSharp keeps C# source files only (no views, assets, resources or data).
#>
[CmdletBinding()]
param(
    [string]$Output = "..\BuildingManagement-clean.zip",
    [switch]$OnlyCSharp
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
# The script lives under scripts/tools, so walk up until the project file is found
# instead of assuming a fixed depth.
$root = $PSScriptRoot
while ($root -and -not (Test-Path -LiteralPath (Join-Path $root 'src\BuildingManagement.Web\BuildingManagementMVC.csproj'))) {
    $parent = Split-Path -Parent $root
    if ($parent -eq $root) { throw 'Could not locate the project root (src\BuildingManagement.Web\BuildingManagementMVC.csproj) above the script.' }
    $root = $parent
}
$root = [System.IO.Path]::GetFullPath($root)
$projectParent = Split-Path -Parent $root

# Only source/project formats are eligible. Binary runtime packages and archives
# are deliberately not eligible, except the OCR traineddata files explicitly allowed below.
$allowedExtensions = @(
    '.cs', '.cshtml', '.cshtml.cs', '.razor', '.razor.cs',
    '.csproj', '.sln', '.slnx', '.props', '.targets',
    '.resx', '.resources', '.json', '.xml', '.config',
    '.css', '.scss', '.js', '.mjs', '.ts', '.html',
    '.svg', '.png', '.jpg', '.jpeg', '.gif', '.ico',
    '.woff', '.woff2', '.ttf', '.eot',
    '.md', '.txt', '.sql', '.yml', '.yaml',
    '.editorconfig', '.gitignore', '.gitattributes',
    '.traineddata'
)
if ($OnlyCSharp) {
    # C# source only: no views, assets, resources or data.
    $allowedExtensions = @('.cs','.cshtml','.css','.js','.json','.csproj','.slnx','.config')
}

$excludedDirectories = @(
    '.git', '.vs', '.idea', '.vscode',
    'bin', 'obj', 'Backups', 'Backup', 'logs', 'keys',
    'artifacts', 'publish', 'Publish', 'TestResults',
    'node_modules', 'packages', 'coverage',
    # Helper scripts and reference documentation are not part of a clean source copy.
    'scripts', 'docs',
    # Generated/deployment database artifacts.
    'Database'
)

$excludedFiles = @(
    '^appsettings\..*\.json$',
    # The root appsettings.json is a checked-in template containing CHANGE_ME placeholders only.
    '^.*\.user$',
    '^.*\.suo$',
    '^.*\.pubxml$',
    '^.*\.publishsettings$',
    '^.*\.pfx$',
    '^.*\.p12$',
    '^.*\.pem$',
    '^.*\.key$',
    '^.*\.cer$',
    '^.*\.crt$',
    '^.*\.bak$',
    '^.*\.old$',
    '^.*\.log$',
    '^.*\.zip$',
    '^.*\.7z$',
    '^.*\.rar$',
    '^.*\.apk$',
    '^.*\.aab$',
    '^.*\.mp4$',
    '^.*\.mov$',
    '^.*\.db$',
    '^.*\.sqlite(3)?$',
    '^.*\.mdf$',
    '^.*\.ldf$',
    '^\.env($|\.)',
    '^secrets?\.',
    '^migration_production\.sql$',
    '^UpgradeLog.*\.htm$'
)

# Resolve output. A bare filename goes beside the project, never inside it.
if ([System.IO.Path]::IsPathRooted($Output)) {
    $outputPath = [System.IO.Path]::GetFullPath($Output)
}
elseif ([System.IO.Path]::GetDirectoryName($Output)) {
    $outputPath = [System.IO.Path]::GetFullPath((Join-Path (Get-Location).Path $Output))
}
else {
    $outputPath = [System.IO.Path]::GetFullPath((Join-Path $projectParent $Output))
}

$rootPrefix = $root.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
if ($outputPath.StartsWith($rootPrefix, [System.StringComparison]::OrdinalIgnoreCase) -or
    $outputPath.Equals($root, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Output ZIP must be outside the project folder. Resolved path: $outputPath"
}

$outputDirectory = Split-Path -Parent $outputPath
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null

$tempRoot = Join-Path $env:TEMP ("bm-source-zip-" + [guid]::NewGuid().ToString('N'))
$included = [System.Collections.Generic.List[string]]::new()
$excludedCount = 0

try {
    New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null

    $files = Get-ChildItem -LiteralPath $root -Recurse -File -Force

    foreach ($file in $files) {
        $relative = $file.FullName.Substring($root.Length).TrimStart('\', '/')
        $parts = $relative -split '[\\/]'
        $name = $file.Name
        $extension = $file.Extension.ToLowerInvariant()

        # Exclude any file nested in a generated, private or helper directory.
        if ($parts | Where-Object { $excludedDirectories -contains $_ }) {
            $excludedCount++
            continue
        }

        # Exclude publish profiles wherever they occur.
        if ($relative -match '(^|[\\/])Properties[\\/]PublishProfiles([\\/]|$)') {
            $excludedCount++
            continue
        }

        if ($excludedFiles | Where-Object { $name -match $_ }) {
            $excludedCount++
            continue
        }

        # OCR language data is the only non-source binary asset admitted.
        $isOcrData = (-not $OnlyCSharp -and $extension -eq '.traineddata' -and $relative -match '^App_Data[\\/]tessdata[\\/]')
        if (($allowedExtensions -notcontains $extension) -and -not $isOcrData) {
            $excludedCount++
            continue
        }

        # Keep only the OCR data and its accompanying license/readme under App_Data.
        if (-not $OnlyCSharp -and $relative -match '^App_Data[\\/]') {
            $isAllowedOcrFile = $isOcrData -or
                ($relative -match '^App_Data[\\/]tessdata[\\/](LICENSE-2\.0\.txt|README\.md)$')
            if (-not $isAllowedOcrFile) {
                $excludedCount++
                continue
            }
        }

        # Never package APK downloads or large product-tour media from wwwroot.
        if ($relative -match '^wwwroot[\\/](downloads|videos)[\\/]') {
            $excludedCount++
            continue
        }

        $destination = Join-Path $tempRoot $relative
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $destination
        $included.Add($relative)
    }

    if ($included.Count -eq 0) {
        throw 'No eligible project source files were found; ZIP was not created.'
    }

    if (Test-Path -LiteralPath $outputPath) {
        Remove-Item -LiteralPath $outputPath -Force
    }

    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $tempRoot, $outputPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

    # Verify archive integrity and enforce the source-only policy on final entries.
    $archive = [System.IO.Compression.ZipFile]::OpenRead($outputPath)
    try {
        $entries = @($archive.Entries | Where-Object { -not [string]::IsNullOrEmpty($_.Name) })
        if ($entries.Count -ne $included.Count) {
            throw "ZIP verification failed: expected $($included.Count) files, found $($entries.Count)."
        }

        $unsafeEntries = @($entries | Where-Object {
            $_.FullName -match '(^|[\\/])(\.git|\.vs|bin|obj|Backups|logs|keys|artifacts|node_modules|PublishProfiles)([\\/]|$)' -or
            $_.FullName -match '(?i)(\.user|\.pubxml|\.pfx|\.p12|\.pem|\.key|\.bak|\.log|\.apk|\.mp4|\.db|\.sqlite3?)$' -or
            $_.FullName -match '(^|[\\/])appsettings\..*\.json$'
        })
        if ($unsafeEntries.Count -gt 0) {
            throw "ZIP verification found excluded content: $($unsafeEntries.FullName -join ', ')"
        }
    }
    finally {
        $archive.Dispose()
    }

    $zipInfo = Get-Item -LiteralPath $outputPath
    Write-Host ''
    Write-Host 'Source-only ZIP created and verified.' -ForegroundColor Green
    Write-Host "Path: $outputPath"
    Write-Host "Included files: $($included.Count)"
    Write-Host "Excluded files: $excludedCount"
    Write-Host ('ZIP size: {0:N2} MB' -f ($zipInfo.Length / 1MB))
}
finally {
    if (Test-Path -LiteralPath $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force
    }
}
