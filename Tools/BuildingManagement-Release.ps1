[CmdletBinding()]
param(
 [ValidateSet('Menu','Full','Android','iOS','Web','API','Tests','Status','DownloadIPA','DownloadAPK','OpenSite','OpenAPK','OpenDownloads')][string]$Action='Menu',
 [string]$RepoPath,[switch]$NoPause
)
$ErrorActionPreference='Stop'
$Repo=if($RepoPath){(Resolve-Path $RepoPath).Path}else{(Resolve-Path (Join-Path $PSScriptRoot '..')).Path}
$OwnerRepo='alaa5366/BuildingManagement-MVC'; $Branch='main'
$CI='dotnet-ci.yml'; $CodeQL='codeql.yml'; $Android='android-release.yml'; $IOS='ios-unsigned-release.yml'; $Web='web-release.yml'
function Gh([string[]]$a){& gh @a;if($LASTEXITCODE -ne 0){throw "gh $($a -join ' ') failed"}}
function GhJson([string[]]$a){$v=& gh @a;if($LASTEXITCODE -ne 0){throw "gh $($a -join ' ') failed"};if(!$v){return $null};return ($v -join "`n")|ConvertFrom-Json}
function Runs([string]$w){@(GhJson @('run','list','--repo',$OwnerRepo,'--workflow',$w,'--branch',$Branch,'--limit','30','--json','databaseId,headSha,status,conclusion,createdAt,url'))}
function WaitRun([long]$id,[string]$label){while($true){$r=GhJson @('run','view',"$id",'--repo',$OwnerRepo,'--json','status,conclusion,url,headSha');Write-Host "$label : $($r.status) $($r.conclusion)";if($r.status -eq 'completed'){if($r.conclusion -ne 'success'){throw "$label failed: $($r.url)"};return $r};Start-Sleep 15}}
function Dispatch([string]$w,[string]$sha,[string]$label){$t=[DateTimeOffset]::UtcNow;Write-Host "Starting $label for $sha" -ForegroundColor Cyan;Gh @('workflow','run',$w,'--repo',$OwnerRepo,'--ref',$Branch);for($i=0;$i -lt 40;$i++){Start-Sleep 3;$r=Runs $w|Where-Object{$_.headSha -eq $sha -and ([DateTimeOffset]$_.createdAt) -ge $t.AddMinutes(-1)}|Select-Object -First 1;if($r){return WaitRun ([long]$r.databaseId) $label}};throw "Could not locate new $label run."}
function Checks([string]$sha){
 $r=Runs $CI|Where-Object headSha -eq $sha|Select-Object -First 1
 if(!$r -or ($r.status -eq 'completed' -and $r.conclusion -ne 'success')){$r=Dispatch $CI $sha 'CI: tests, coverage, security audit, Android/iOS builds'}elseif($r.status -ne 'completed'){$r=WaitRun ([long]$r.databaseId) 'CI'}else{Write-Host 'CI already passed for this commit.' -ForegroundColor Green}
 if($r.conclusion -ne 'success'){throw 'CI did not pass; production publishing is blocked.'}
 $q=Runs $CodeQL|Where-Object headSha -eq $sha|Select-Object -First 1
 if(!$q){throw "No CodeQL run found for $sha. Push to main and wait for CodeQL; release blocked."}
 if($q.status -ne 'completed'){$q=WaitRun ([long]$q.databaseId) 'CodeQL'}
 if($q.conclusion -ne 'success'){throw 'CodeQL did not pass; production publishing is blocked.'}
 Write-Host 'CI + CodeQL passed for exact main commit.' -ForegroundColor Green
}
function ConfirmRelease([string]$what){Write-Host "`n$what" -ForegroundColor Yellow;return ((Read-Host 'Type YES to publish to production') -ceq 'YES')}
function WebRelease([string]$sha){for($i=0;$i -lt 120;$i++){$r=Runs $Web|Where-Object headSha -eq $sha|Select-Object -First 1;if($r){return WaitRun ([long]$r.databaseId) 'Web + Mobile API deployment'};Start-Sleep 10};throw 'Automatic Web/API release not found.'}
function Release([string]$what){$sha=(& gh api "repos/$OwnerRepo/commits/$Branch" --jq '.sha');if($LASTEXITCODE -ne 0 -or !$sha){throw 'Cannot read main SHA'};$sha=$sha.Trim();Write-Host "`nRepository: $OwnerRepo`nBranch: main`nCommit: $sha";Checks $sha
 switch($what){
  'Tests'{Write-Host 'CI and CodeQL succeeded. No deployment requested.' -ForegroundColor Green;return}
  'Android'{if(!(ConfirmRelease 'Signed Android APK build + production upload')){return};Dispatch $Android $sha 'Android release'|Out-Null}
  'iOS'{if(!(ConfirmRelease 'Unsigned iOS IPA build + production upload')){return};Dispatch $IOS $sha 'iOS unsigned IPA release'|Out-Null}
  'Web'{if(!(ConfirmRelease 'Web production deployment')){return};WebRelease $sha|Out-Null}
  'API'{Write-Host 'Mobile API is hosted inside the ASP.NET web app; it deploys with Web.' -ForegroundColor Cyan;if(!(ConfirmRelease 'Deploy Web host (includes Mobile API)')){return};WebRelease $sha|Out-Null}
  'Full'{if(!(ConfirmRelease 'FULL: Web + API + Android + iOS production releases')){return};Dispatch $Android $sha 'Android release'|Out-Null;Dispatch $IOS $sha 'iOS unsigned IPA release'|Out-Null;WebRelease $sha|Out-Null;Write-Host 'FULL RELEASE SUCCEEDED.' -ForegroundColor Green}
 }
}
function Download([string]$w){$r=Runs $w|Where-Object{$_.status -eq 'completed' -and $_.conclusion -eq 'success'}|Select-Object -First 1;if(!$r){throw "No successful run for $w"};$d=Join-Path $Repo 'ReleaseDownloads';New-Item -ItemType Directory -Force $d|Out-Null;Gh @('run','download',"$($r.databaseId)",'--repo',$OwnerRepo,'--dir',$d);Write-Host "Saved artifacts to $d" -ForegroundColor Green}
try{
 if(!(Test-Path (Join-Path $Repo '.git'))){throw "Repository not found: $Repo"};Push-Location $Repo
 if(!(Get-Command gh -ErrorAction SilentlyContinue)){throw 'GitHub CLI gh is not installed or not in PATH.'};Gh @('auth','status','--hostname','github.com')
 if($Action -eq 'Menu'){
  Write-Host "`n=== BUILDING MANAGEMENT RELEASE MANAGER ===" -ForegroundColor Cyan
  Write-Host '1. Full release  - Web + API + Android + iOS + tests/security'
  Write-Host '2. Android       - Signed APK + production upload'
  Write-Host '3. iOS           - Unsigned IPA + production upload'
  Write-Host '4. Web           - Website deployment'
  Write-Host '5. API           - Mobile API (deployed with Web host)'
  Write-Host '6. Tests / CI    - Tests + coverage + audit + Android/iOS build only'
  Write-Host '7. Status        - Recent GitHub Actions runs'
  Write-Host '8. Download IPA  - Latest successful iOS artifact'
  Write-Host '9. Download APK  - Latest successful Android artifact'
  Write-Host '10. Open website';Write-Host '0. Exit'
  $c=Read-Host 'Choose option';$Action=switch($c){'1'{'Full'}'2'{'Android'}'3'{'iOS'}'4'{'Web'}'5'{'API'}'6'{'Tests'}'7'{'Status'}'8'{'DownloadIPA'}'9'{'DownloadAPK'}'10'{'OpenSite'}'0'{'Exit'}default{throw 'Invalid choice'}}
 }
 switch($Action){
  'Exit'{return}
  {$_ -in 'Full','Android','iOS','Web','API','Tests'}{Release $Action}
  'Status'{Gh @('run','list','--repo',$OwnerRepo,'--branch',$Branch,'--limit','15')}
  'DownloadIPA'{Download $IOS}
  'DownloadAPK'{Download $Android}
  'OpenSite'{Start-Process 'https://building-management.runasp.net/'}
  'OpenAPK'{Start-Process 'https://building-management.runasp.net/downloads/android/BuildingManagement-latest.apk'}
  'OpenDownloads'{New-Item -ItemType Directory -Force (Join-Path $Repo 'ReleaseDownloads')|Out-Null;Start-Process (Join-Path $Repo 'ReleaseDownloads')}
 }
}catch{Write-Host "`nERROR: $($_.Exception.Message)" -ForegroundColor Red;exit 1}
finally{if((Get-Location).Path -eq $Repo){Pop-Location};if(!$NoPause -and $Host.Name -eq 'ConsoleHost'){Read-Host 'Press Enter to close'|Out-Null}}
