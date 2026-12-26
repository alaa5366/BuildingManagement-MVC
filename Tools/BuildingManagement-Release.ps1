[CmdletBinding()]
param(
    [ValidateSet('Menu','Full','Android','iOS','Web','API','Tests','Status','DownloadIPA','DownloadAPK','OpenSite','OpenAPK','OpenDownloads')][string]$Action='Menu',
    [string]$RepoPath,
    [switch]$NoPause
)
$ErrorActionPreference='Stop'

$script:OwnerRepo='alaa5366/BuildingManagement-MVC'
$script:Branch='main'
$script:WorkflowCI='dotnet-ci.yml'
$script:WorkflowCodeQL='codeql.yml'
$script:WorkflowAndroid='android-release.yml'
$script:WorkflowIOS='ios-unsigned-release.yml'
$script:WorkflowWeb='web-release.yml'
$script:GhExe=$null
$script:Repo=$null

function Write-Info([string]$Message){Write-Host $Message -ForegroundColor Cyan}
function Write-Success([string]$Message){Write-Host $Message -ForegroundColor Green}
function Write-WarnLine([string]$Message){Write-Host $Message -ForegroundColor Yellow}
function Write-ErrLine([string]$Message){Write-Host $Message -ForegroundColor Red}

function Resolve-RepoPath{
    if($RepoPath){return (Resolve-Path -LiteralPath $RepoPath -ErrorAction Stop).Path}
    return (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..') -ErrorAction Stop).Path
}

function Resolve-GhExe{
    if($script:GhExe){return $script:GhExe}
    $cmd=Get-Command gh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if(-not $cmd){throw 'GitHub CLI (gh) is not installed or not available in PATH.'}
    $script:GhExe=$cmd.Source
    return $script:GhExe
}

function Invoke-Gh{
    param([string[]]$Arguments)
    $exe=Resolve-GhExe
    & $exe @Arguments
    if($LASTEXITCODE -ne 0){
        throw "gh $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

function Invoke-GhJson{
    param([string[]]$Arguments)
    $exe=Resolve-GhExe
    $output=& $exe @Arguments 2>&1
    if($LASTEXITCODE -ne 0){
        $details=($output | Out-String).Trim()
        if($details){throw "gh $($Arguments -join ' ') failed: $details"}
        throw "gh $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
    $text=($output | Out-String).Trim()
    if(-not $text){return $null}
    return $text | ConvertFrom-Json
}

function Assert-GhAuth{
    Resolve-GhExe | Out-Null
    Invoke-Gh @('auth','status','--hostname','github.com')
}

function Get-Runs{
    param([string]$Workflow)
    $result=Invoke-GhJson @('run','list','--repo',$script:OwnerRepo,'--workflow',$Workflow,'--branch',$script:Branch,'--limit','30','--json','databaseId,headSha,status,conclusion,createdAt,displayTitle,url')
    if($null -eq $result){return @()}
    return @($result)
}

function Wait-ForRun{
    param([long]$RunId,[string]$Label)
    while($true){
        $run=Invoke-GhJson @('run','view',"$RunId",'--repo',$script:OwnerRepo,'--json','status,conclusion,url')
        if($null -eq $run){throw "$Label run not found."}
        $status=$run.status
        $conclusion=$run.conclusion
        Write-Host "$Label : status=$status conclusion=$conclusion"
        if($status -eq 'completed'){
            if($conclusion -ne 'success'){
                throw "$Label failed: $($run.url)"
            }
            return $run
        }
        Start-Sleep -Seconds 15
    }
}

function Dispatch-Workflow{
    param([string]$Workflow,[string]$Sha,[string]$Label)
    $startTime=[DateTimeOffset]::UtcNow
    Write-Info "Dispatching $Label for commit $Sha ..."
    Invoke-Gh @('workflow','run',$Workflow,'--repo',$script:OwnerRepo,'--ref',$script:Branch)
    for($i=0;$i -lt 40;$i++){
        Start-Sleep -Seconds 3
        $runs=Get-Runs $Workflow
        $match=$runs | Where-Object { $_.headSha -eq $Sha -and ([DateTimeOffset]$_.createdAt) -ge $startTime } | Select-Object -First 1
        if($match){
            Write-Info "Found run: $($match.url)"
            return Wait-ForRun -RunId ([long]$match.databaseId) -Label $Label
        }
    }
    throw "Could not locate the dispatched $Label run for commit $Sha."
}

function Get-HeadSha{
    $exe=Resolve-GhExe
    $sha=& $exe api "repos/$script:OwnerRepo/commits/$script:Branch" --jq '.sha'
    if($LASTEXITCODE -ne 0 -or -not $sha){throw "Cannot read latest commit SHA for $script:OwnerRepo@$script:Branch."}
    return $sha.Trim()
}

function Assert-ChecksPassed{
    param([string]$Sha)
    $ciRuns=Get-Runs $script:WorkflowCI
    $ciRun=$ciRuns | Where-Object { $_.headSha -eq $Sha } | Select-Object -First 1
    if(-not $ciRun){
        $ciRun=Dispatch-Workflow -Workflow $script:WorkflowCI -Sha $Sha -Label 'CI'
    }
    if($ciRun.status -ne 'completed'){
        $ciRun=Wait-ForRun -RunId ([long]$ciRun.databaseId) -Label 'CI'
    }
    if($ciRun.conclusion -ne 'success'){
        throw 'CI did not pass; production publishing is blocked.'
    }

    $codeQlRuns=Get-Runs $script:WorkflowCodeQL
    $codeQlRun=$codeQlRuns | Where-Object { $_.headSha -eq $Sha } | Select-Object -First 1
    if(-not $codeQlRun){
        throw "No CodeQL run found for commit $Sha. Push/trigger CodeQL for main and wait for success before release."
    }
    if($codeQlRun.status -ne 'completed'){
        $codeQlRun=Wait-ForRun -RunId ([long]$codeQlRun.databaseId) -Label 'CodeQL'
    }
    if($codeQlRun.conclusion -ne 'success'){
        throw "CodeQL did not pass; production publishing is blocked. Run: $($codeQlRun.url)"
    }
    Write-Success 'CI + CodeQL passed for the exact main commit.'
}

function Confirm-Release{
    param([string]$What)
    Write-WarnLine ''
    Write-WarnLine "Production action: $What"
    Write-WarnLine "Repository: $script:OwnerRepo"
    Write-WarnLine "Branch: $script:Branch"
    $confirmation=Read-Host 'Type YES to continue'
    return ($confirmation -ceq 'YES')
}

function Wait-ForWebRelease{
    param([string]$Sha)
    Write-Info 'Waiting for automatic Web + Mobile API deployment workflow...'
    for($i=0;$i -lt 120;$i++){
        $run=Get-Runs $script:WorkflowWeb | Where-Object { $_.headSha -eq $Sha } | Select-Object -First 1
        if($run){
            Write-Info "Found web deployment run: $($run.url)"
            return Wait-ForRun -RunId ([long]$run.databaseId) -Label 'Web + Mobile API deployment'
        }
        Start-Sleep -Seconds 10
    }
    throw "Automatic Web/API release workflow was not found for commit $Sha."
}

function Invoke-Release{
    param([string]$What)
    Assert-GhAuth
    $sha=Get-HeadSha
    Write-Host ''
    Write-Info '=== Release Context ==='
    Write-Host "Repository : $script:OwnerRepo"
    Write-Host "Branch     : $script:Branch"
    Write-Host "Commit     : $sha"
    Write-Host "Action     : $What"
    Write-Host ''
    Assert-ChecksPassed -Sha $Sha

    switch($What){
        'Tests'{Write-Success 'CI and CodeQL succeeded. No deployment requested.'; return}
        'Android'{if(!(Confirm-Release 'Build signed Android APK and upload production artifact')){Write-WarnLine 'Cancelled.'; return}; Dispatch-Workflow -Workflow $script:WorkflowAndroid -Sha $Sha -Label 'Android release' | Out-Null; Write-Success 'Android release completed.'}
        'iOS'{if(!(Confirm-Release 'Build unsigned iOS IPA and upload production artifact')){Write-WarnLine 'Cancelled.'; return}; Dispatch-Workflow -Workflow $script:WorkflowIOS -Sha $Sha -Label 'iOS unsigned IPA release' | Out-Null; Write-Success 'iOS release completed.'}
        'Web'{if(!(Confirm-Release 'Deploy website to production')){Write-WarnLine 'Cancelled.'; return}; Wait-ForWebRelease -Sha $Sha | Out-Null; Write-Success 'Web deployment completed.'}
        'API'{Write-Info 'The mobile API is hosted inside the ASP.NET web app and deploys with the Web workflow.'; if(!(Confirm-Release 'Deploy Web host (includes Mobile API) to production')){Write-WarnLine 'Cancelled.'; return}; Wait-ForWebRelease -Sha $Sha | Out-Null; Write-Success 'Web/API deployment completed.'}
        'Full'{if(!(Confirm-Release 'FULL release: Web + API + Android + iOS')){Write-WarnLine 'Cancelled.'; return}; Dispatch-Workflow -Workflow $script:WorkflowAndroid -Sha $Sha -Label 'Android release' | Out-Null; Dispatch-Workflow -Workflow $script:WorkflowIOS -Sha $Sha -Label 'iOS unsigned IPA release' | Out-Null; Wait-ForWebRelease -Sha $Sha | Out-Null; Write-Success 'FULL release completed.'}
        default{throw "Unsupported release action: $What"}
    }
}

function Get-DownloadFolder{
    $folder=Join-Path $script:Repo 'ReleaseDownloads'
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    return $folder
}

function Download-LatestArtifact{
    param([string]$Workflow,[string]$Label)
    Assert-GhAuth
    $run=Get-Runs $Workflow | Where-Object { $_.status -eq 'completed' -and $_.conclusion -eq 'success' } | Select-Object -First 1
    if(-not $run){throw "No successful completed run found for $Label ($Workflow)."}
    $destination=Get-DownloadFolder
    Write-Info "Downloading $Label artifact from run $($run.databaseId)..."
    Write-Host "Run: $($run.url)"
    Invoke-Gh @('run','download',"$($run.databaseId)",'--repo',$script:OwnerRepo,'--dir',$destination)
    Write-Success "Artifacts saved to: $destination"
}

function Show-Status{
    Assert-GhAuth
    Write-Info "Recent GitHub Actions runs for $script:OwnerRepo ($script:Branch)"
    Invoke-Gh @('run','list','--repo',$script:OwnerRepo,'--branch',$script:Branch,'--limit','15')
}

function Show-Menu{
    while($true){
        Write-Host ''
        Write-Info '=== BUILDING MANAGEMENT RELEASE MANAGER ==='
        Write-Host '1.  Full release     - Web + API + Android + iOS (with CI/CodeQL gates)'
        Write-Host '2.  Android          - Signed APK + production upload'
        Write-Host '3.  iOS              - Unsigned IPA + production upload'
        Write-Host '4.  Web              - Website deployment'
        Write-Host '5.  API              - Mobile API (deployed with Web host)'
        Write-Host '6.  Tests / CI       - Tests, coverage, audit, build checks'
        Write-Host '7.  Status           - Recent GitHub Actions runs'
        Write-Host '8.  Download IPA     - Latest successful iOS artifact'
        Write-Host '9.  Download APK     - Latest successful Android artifact'
        Write-Host '10. Open website'
        Write-Host '11. Open APK URL'
        Write-Host '12. Open downloads'
        Write-Host '0.  Exit'
        $choice=Read-Host 'Choose option'
        $selected = switch ($choice) {
            '1' { 'Full' }
            '2' { 'Android' }
            '3' { 'iOS' }
            '4' { 'Web' }
            '5' { 'API' }
            '6' { 'Tests' }
            '7' { 'Status' }
            '8' { 'DownloadIPA' }
            '9' { 'DownloadAPK' }
            '10' { 'OpenSite' }
            '11' { 'OpenAPK' }
            '12' { 'OpenDownloads' }
            '0' { 'Exit' }
            default { $null }
        }
        if(-not $selected){Write-WarnLine 'Invalid choice.'; continue}
        if($selected -eq 'Exit'){return}
        Invoke-Action -SelectedAction $selected
    }
}

function Invoke-Action{
    param([string]$SelectedAction)
    switch($SelectedAction){
        'Full'{Invoke-Release -What 'Full'}
        'Android'{Invoke-Release -What 'Android'}
        'iOS'{Invoke-Release -What 'iOS'}
        'Web'{Invoke-Release -What 'Web'}
        'API'{Invoke-Release -What 'API'}
        'Tests'{Invoke-Release -What 'Tests'}
        'Status'{Show-Status}
        'DownloadIPA'{Download-LatestArtifact -Workflow $script:WorkflowIOS -Label 'iOS IPA'}
        'DownloadAPK'{Download-LatestArtifact -Workflow $script:WorkflowAndroid -Label 'Android APK'}
        'OpenSite'{Start-Process 'https://building-management.runasp.net/' | Out-Null; Write-Success 'Opened website.'}
        'OpenAPK'{Start-Process 'https://building-management.runasp.net/downloads/android/BuildingManagement-latest.apk' | Out-Null; Write-Success 'Opened APK URL.'}
        'OpenDownloads'{ $folder=Get-DownloadFolder; Start-Process $folder | Out-Null; Write-Success "Opened downloads folder: $folder"}
        default{throw "Unsupported action: $SelectedAction"}
    }
}

$exitCode=0
try{
    $script:Repo=Resolve-RepoPath
    if(-not (Test-Path -LiteralPath (Join-Path $script:Repo '.git'))){
        throw "Repository not found or not a git repo: $script:Repo"
    }
    Push-Location -LiteralPath $script:Repo
    if($Action -eq 'Menu'){
        Show-Menu
    }
    else{
        Invoke-Action -SelectedAction $Action
    }
}
catch{
    $exitCode=1
    Write-ErrLine ''
    Write-ErrLine "ERROR: $($_.Exception.Message)"
}
finally{
    if((Get-Location).Path -eq $script:Repo){Pop-Location}
    if(-not $NoPause -and $Host.Name -eq 'ConsoleHost' -and $Action -eq 'Menu'){
        Read-Host 'Press Enter to close' | Out-Null
    }
}
exit $exitCode
