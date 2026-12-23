[CmdletBinding()]
param([string]$ApkPath = 'D:\Projects\BuildingManagement-MVC\artifacts\mobile\local-release\BuildingManagement-latest.apk')
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$expectedSigner = '50AB862E39808A2CCFBA156B362C5DA132B7D006CD4D3C5C6119641EE08A12C3'
$publicUrl = 'https://building-management.runasp.net/downloads/android/BuildingManagement-latest.apk'
$remoteDirectory = '/wwwroot/wwwroot/downloads/android'
$fileName = 'BuildingManagement-latest.apk'
if (-not (Test-Path -LiteralPath $ApkPath -PathType Leaf)) { throw "APK not found: $ApkPath" }
$apk = (Resolve-Path -LiteralPath $ApkPath).Path
$item = Get-Item -LiteralPath $apk
$localHash = (Get-FileHash -LiteralPath $apk -Algorithm SHA256).Hash.ToUpperInvariant()
$expectedSha256 = $localHash
$sdk = $env:ANDROID_HOME
if (-not $sdk) { $sdk = $env:ANDROID_SDK_ROOT }
if (-not $sdk) { throw 'ANDROID_HOME/ANDROID_SDK_ROOT is not configured; cannot verify APK signer.' }
$bt = Get-ChildItem (Join-Path $sdk 'build-tools') -Directory | Sort-Object { [version]($_.Name -replace '-.*$','') } -Descending | Select-Object -First 1
if (-not $bt) { throw 'Android SDK build-tools not found.' }
$signerTool = Join-Path $bt.FullName 'apksigner.bat'
$signature = & $signerTool verify --verbose --print-certs $apk 2>&1
if ($LASTEXITCODE -ne 0) { throw 'APK signature verification failed; upload stopped.' }
$m = [regex]::Match(($signature -join [Environment]::NewLine), '(?i)certificate SHA-256 digest:\s*([0-9a-f]{64})')
if (-not $m.Success -or $m.Groups[1].Value.ToUpperInvariant() -ne $expectedSigner) { throw 'APK signer does not match the production signing certificate; upload stopped.' }
[xml]$profile = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\Properties\PublishProfiles\FTPProfile.pubxml') -Raw
$ftpHost = ([string]$profile.Project.PropertyGroup.publishUrl).Trim()
$user = ([string]$profile.Project.PropertyGroup.UserName).Trim()
if (-not $ftpHost -or -not $user) { throw 'FTP host/user missing from FTPProfile.pubxml.' }
function Invoke-FtpsRequest([string]$Path, [string]$Method, [string]$UserName, [string]$Password, [string]$RenameTo = $null) {
    $uri = [Uri]("ftp://$ftpHost$Path")
    $req = [Net.FtpWebRequest]::Create($uri)
    $req.Method = $Method
    $req.Credentials = New-Object Net.NetworkCredential($UserName, $Password)
    $req.EnableSsl = $true; $req.UsePassive = $true; $req.UseBinary = $true
    $req.KeepAlive = $false; $req.Timeout = 120000; $req.ReadWriteTimeout = 120000
    if ($RenameTo) { $req.RenameTo = $RenameTo }
    return $req
}
$secure = Read-Host "Enter Monster ASP.NET FTP password for $user (input hidden)" -AsSecureString
$ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
$password = $null
$tempName = '.BuildingManagement-latest-' + [guid]::NewGuid().ToString('N') + '.apk'
$backupName = '.BuildingManagement-latest-backup-' + [guid]::NewGuid().ToString('N') + '.apk'
$tempPath = "$remoteDirectory/$tempName"
$finalPath = "$remoteDirectory/$fileName"
$backupPath = "$remoteDirectory/$backupName"
$oldMoved = $false
$newPromoted = $false
try {
    $password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
    $req = Invoke-FtpsRequest $tempPath ([Net.WebRequestMethods+Ftp]::UploadFile) $user $password
    $req.ContentLength = $item.Length
    $out = $null; $input = $null
    try {
        $out = $req.GetRequestStream()
        $input = [IO.File]::OpenRead($apk)
        $input.CopyTo($out)
    } finally {
        if ($input) { $input.Dispose() }
        if ($out) { $out.Dispose() }
    }
    $resp = $req.GetResponse()
    try { Write-Host ("TEMP_UPLOAD_OK " + $resp.StatusDescription.Trim()) } finally { $resp.Dispose() }
    $renameOld = Invoke-FtpsRequest $finalPath ([Net.WebRequestMethods+Ftp]::Rename) $user $password $backupName
    $resp = $renameOld.GetResponse()
    try { $oldMoved = $true; Write-Host 'CURRENT_APK_BACKED_UP' } finally { $resp.Dispose() }
    try {
        $renameNew = Invoke-FtpsRequest $tempPath ([Net.WebRequestMethods+Ftp]::Rename) $user $password $fileName
        $resp = $renameNew.GetResponse()
        try { $newPromoted = $true; Write-Host 'NEW_APK_PROMOTED' } finally { $resp.Dispose() }
    } catch {
        if ($oldMoved) {
            $restore = Invoke-FtpsRequest $backupPath ([Net.WebRequestMethods+Ftp]::Rename) $user $password $fileName
            $rr = $restore.GetResponse(); $rr.Dispose(); $oldMoved = $false
        }
        throw
    }
    $download = Join-Path ([IO.Path]::GetTempPath()) ("bm-apk-public-" + [guid]::NewGuid().ToString('N') + '.apk')
    try {
        Invoke-WebRequest -Uri $publicUrl -OutFile $download -UseBasicParsing -TimeoutSec 120
        $remoteItem = Get-Item -LiteralPath $download
        $remoteHash = (Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash.ToUpperInvariant()
        if ($remoteHash -ne $expectedSha256 -or $remoteItem.Length -ne $item.Length) {
            throw "Public APK verification failed. Expected SHA256=$expectedSha256 size=$($item.Length); got SHA256=$remoteHash size=$($remoteItem.Length). Backup retained at $backupPath."
        }
        Write-Host 'ANDROID_PRODUCTION_UPLOAD_AND_PUBLIC_VERIFICATION_SUCCEEDED'
        Write-Host "Public URL: $publicUrl"
        Write-Host "Size: $($remoteItem.Length) bytes"
        Write-Host "SHA256: $remoteHash"
        Write-Host "Signer: $expectedSigner"
    } finally { Remove-Item -LiteralPath $download -Force -ErrorAction SilentlyContinue }
    if ($oldMoved) {
        try {
            $del = Invoke-FtpsRequest $backupPath ([Net.WebRequestMethods+Ftp]::DeleteFile) $user $password
            $dr = $del.GetResponse(); $dr.Dispose(); $oldMoved = $false
            Write-Host 'PREVIOUS_APK_BACKUP_CLEANED_UP'
        } catch { Write-Warning "New APK verified; previous APK backup retained at $backupPath because cleanup failed." }
    }
} catch {
    if (-not $newPromoted) {
        try {
            $cleanup = Invoke-FtpsRequest $tempPath ([Net.WebRequestMethods+Ftp]::DeleteFile) $user $password
            $cr = $cleanup.GetResponse(); $cr.Dispose()
        } catch { }
    }
    throw "FTPS APK deployment did not complete. No plaintext FTP fallback was attempted. Details: $($_.Exception.Message)"
} finally {
    $password = $null; $secure = $null
    if ($ptr -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
}
