[CmdletBinding()]
param([string]$RepoPath)

# Console menu launcher. No Windows Forms or graphical dependencies.
$ErrorActionPreference = 'Stop'
$tools = Split-Path -Parent $MyInvocation.MyCommand.Path
$engine = Join-Path $tools 'BuildingManagement-Release.ps1'
$repo = if ($RepoPath) { $RepoPath } else { (Resolve-Path (Join-Path $tools '..')).Path }

$actions = @{
    '1' = 'Full'
    '2' = 'Android'
    '3' = 'iOS'
    '4' = 'Web'
    '5' = 'API'
    '6' = 'Tests'
    '7' = 'Status'
    '8' = 'DownloadIPA'
    '9' = 'DownloadAPK'
    '10' = 'OpenSite'
    '11' = 'OpenAPK'
    '12' = 'OpenDownloads'
}

while ($true) {
    Clear-Host
    Write-Host '==============================================' -ForegroundColor Cyan
    Write-Host '       BUILDING MANAGEMENT RELEASE MENU       ' -ForegroundColor Cyan
    Write-Host '==============================================' -ForegroundColor Cyan
    Write-Host ' 1. Full release       - Web + API + Android + iOS'
    Write-Host ' 2. Android APK        - Build, sign and upload'
    Write-Host ' 3. iOS IPA            - Build unsigned IPA'
    Write-Host ' 4. Web + API          - Publish website and hosted API'
    Write-Host ' 5. Mobile API         - Published with the Web host'
    Write-Host ' 6. Tests & Security   - CI, tests, coverage and audit'
    Write-Host ' 7. Pipeline status    - Recent GitHub Actions runs'
    Write-Host ' 8. Download IPA       - Latest successful artifact'
    Write-Host ' 9. Download APK       - Latest successful artifact'
    Write-Host '10. Open live website'
    Write-Host '11. Open latest APK URL'
    Write-Host '12. Open downloads folder'
    Write-Host ' 0. Exit'
    Write-Host '----------------------------------------------'
    $choice = Read-Host 'Choose an option'

    if ($choice -eq '0') { break }
    if (-not $actions.ContainsKey($choice)) {
        Write-Host 'Invalid choice. Try again.' -ForegroundColor Yellow
        Start-Sleep -Seconds 1
        continue
    }

    Write-Host ''
    & $engine -RepoPath $repo -Action $actions[$choice] -NoPause
    Write-Host ''
    [void](Read-Host 'Press Enter to return to the main menu')
}
