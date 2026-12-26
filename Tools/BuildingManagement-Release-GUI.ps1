[CmdletBinding()]
param([string]$RepoPath)

$ErrorActionPreference = 'Stop'

$tools = Split-Path -Parent $MyInvocation.MyCommand.Path
$engine = Join-Path $tools 'BuildingManagement-Release.ps1'

if ($RepoPath) {
    $repo = $RepoPath
} else {
    $repo = (Resolve-Path -LiteralPath (Join-Path $tools '..')).Path
}

$menuItems = @(
    @{ Key = '1'; Action = 'Full';       Label = 'Full release       - Web + API + Android + iOS (with CI/CodeQL gates)' },
    @{ Key = '2'; Action = 'Android';     Label = 'Android            - Signed APK + production upload' },
    @{ Key = '3'; Action = 'iOS';         Label = 'iOS                - Unsigned IPA + production upload' },
    @{ Key = '4'; Action = 'Web';         Label = 'Web                - Website deployment' },
    @{ Key = '5'; Action = 'API';         Label = 'API                - Mobile API (deployed with Web host)' },
    @{ Key = '6'; Action = 'Tests';       Label = 'Tests / CI         - Tests, coverage, audit, build checks' },
    @{ Key = '7'; Action = 'Status';      Label = 'Pipeline status    - Recent GitHub Actions runs' },
    @{ Key = '8'; Action = 'DownloadIPA'; Label = 'Download IPA       - Latest successful iOS artifact' },
    @{ Key = '9'; Action = 'DownloadAPK'; Label = 'Download APK       - Latest successful Android artifact' },
    @{ Key = '10'; Action = 'OpenSite';   Label = 'Open live website' },
    @{ Key = '11'; Action = 'OpenAPK';   Label = 'Open latest APK URL' },
    @{ Key = '12'; Action = 'OpenDownloads'; Label = 'Open downloads folder' },
    @{ Key = '0'; Action = 'Exit';       Label = 'Exit' }
)

function Show-Menu {
    Write-Host '==============================================' -ForegroundColor Cyan
    Write-Host '       BUILDING MANAGEMENT RELEASE MENU       ' -ForegroundColor Cyan
    Write-Host '==============================================' -ForegroundColor Cyan
    foreach ($item in $menuItems) {
        Write-Host ("{0}. {1}" -f $item.Key, $item.Label)
    }
    Write-Host '----------------------------------------------'
}

function Get-PowerShellCommand {
    $cmd = Get-Command pwsh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }
    $cmd = Get-Command powershell -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }
    throw 'Neither pwsh nor powershell was found.'
}

while ($true) {
    Show-Menu
    $choice = Read-Host 'Choose an option'

    $item = $menuItems | Where-Object { $_.Key -eq $choice }
    if (-not $item) {
        Write-Host 'Invalid choice. Try again.' -ForegroundColor Yellow
        Start-Sleep -Seconds 1
        continue
    }

    if ($item.Action -eq 'Exit') {
        break
    }

    $psExe = Get-PowerShellCommand
    & $psExe -NoLogo -NoProfile -ExecutionPolicy Bypass -File $engine -Action $item.Action -RepoPath $repo -NoPause
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'The selected action failed.' -ForegroundColor Red
    }
    Write-Host ''
    [void](Read-Host 'Press Enter to return to the main menu')
}

