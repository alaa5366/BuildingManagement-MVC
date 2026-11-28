[CmdletBinding()]
param([int]$TimeoutMinutes = 75)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$ownerRepo = 'alaa5366/BuildingManagement-MVC'
$workflow = 'android-release.yml'

function Invoke-Gh {
    param([string[]]$Arguments)
    $output = & $script:GhPath @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "GitHub CLI failed ($LASTEXITCODE): $($output -join [Environment]::NewLine)"
    }
    return $output
}

$ghCommand = Get-Command gh -ErrorAction SilentlyContinue
$script:GhPath = if ($ghCommand) { $ghCommand.Source } else { Join-Path $env:ProgramFiles 'GitHub CLI\gh.exe' }
if (-not (Test-Path $script:GhPath)) {
    throw 'GitHub CLI is not installed. Install GitHub CLI, then run this publish again.'
}

Push-Location $repo
try {
    $branch = (& git branch --show-current).Trim()
    if ($branch -ne 'main') { throw "Publish is allowed only from main; current branch is '$branch'." }

    $changes = & git status --porcelain
    if ($changes) { throw 'The working tree has uncommitted changes. Commit/push them to main before publishing so the website and APK use the same source.' }

    & git fetch origin main
    if ($LASTEXITCODE -ne 0) { throw 'Could not fetch origin/main; publish stopped.' }
    $headSha = (& git rev-parse HEAD).Trim()
    $remoteSha = (& git rev-parse origin/main).Trim()
    if ($headSha -ne $remoteSha) { throw "Local main ($headSha) is not equal to origin/main ($remoteSha). Pull/push main before publishing." }

    Invoke-Gh -Arguments @('auth', 'status', '--hostname', 'github.com') | Out-Null

    Write-Host "Starting signed Android release for main at $headSha ..."
    $startedAt = [DateTime]::UtcNow
    Invoke-Gh -Arguments @('workflow', 'run', $workflow, '--ref', 'main', '--repo', $ownerRepo) | ForEach-Object { Write-Host $_ }

    $run = $null
    $deadline = [DateTime]::UtcNow.AddMinutes(3)
    while ([DateTime]::UtcNow -lt $deadline -and -not $run) {
        $runsJson = Invoke-Gh -Arguments @('run', 'list', '--workflow', $workflow, '--branch', 'main', '--repo', $ownerRepo, '--limit', '20', '--json', 'databaseId,headSha,status,event,createdAt')
        $runs = ($runsJson -join [Environment]::NewLine) | ConvertFrom-Json
        $run = $runs |
            Where-Object {
                $_.headSha -eq $headSha -and
                $_.event -eq 'workflow_dispatch' -and
                ([DateTime]::Parse($_.createdAt).ToUniversalTime() -ge $startedAt.AddMinutes(-1))
            } |
            Sort-Object { [DateTime]::Parse($_.createdAt) } -Descending |
            Select-Object -First 1
        if (-not $run) { Start-Sleep -Seconds 5 }
    }
    if (-not $run) { throw 'GitHub accepted no matching Android workflow run within 3 minutes.' }

    Write-Host "Android workflow run: $($run.databaseId)"
    $deadline = [DateTime]::UtcNow.AddMinutes($TimeoutMinutes)
    do {
        Start-Sleep -Seconds 10
        $stateJson = Invoke-Gh -Arguments @('run', 'view', "$($run.databaseId)", '--repo', $ownerRepo, '--json', 'status,conclusion,url')
        $state = ($stateJson -join [Environment]::NewLine) | ConvertFrom-Json
        Write-Host "Android release status: $($state.status)"
        if ($state.status -eq 'completed') {
            if ($state.conclusion -ne 'success') {
                throw "Signed Android release failed (conclusion: $($state.conclusion)). Website deployment was cancelled. Run: $($state.url)"
            }
            Write-Host "Signed APK uploaded and production download verified: $($state.url)"
            break
        }
        if ([DateTime]::UtcNow -ge $deadline) {
            throw "Android release exceeded $TimeoutMinutes minutes. Website deployment was cancelled. Run: $($state.url)"
        }
    } while ($true)
}
finally {
    Pop-Location
}
