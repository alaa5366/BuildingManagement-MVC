[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$expectedSha256 = 'B1243D390EA3EB29D01043B1FD9F98E187BCE153B89BD0DEEE9E4D84DD1772D2'
$expectedSize = 19566260L
$expectedSigner = '50AB862E39808A2CCFBA156B362C5DA132B7D006CD4D3C5C6119641EE08A12C3'
$publicUrl = 'https://building-management.runasp.net/downloads/android/BuildingManagement-latest.apk'
$sdk = $env:ANDROID_HOME
if (-not $sdk) { $sdk = $env:ANDROID_SDK_ROOT }
if (-not $sdk) { throw 'Android SDK is required to verify the published APK signature.' }
$buildTools = Get-ChildItem (Join-Path $sdk 'build-tools') -Directory | Sort-Object { [version]($_.Name -replace '-.*$','') } -Descending | Select-Object -First 1
if (-not $buildTools) { throw 'Android SDK build-tools not found.' }
$apksigner = Join-Path $buildTools.FullName 'apksigner.bat'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('bm-apk-verify-' + [guid]::NewGuid().ToString('N') + '.apk')
try {
    Invoke-WebRequest -Uri $publicUrl -OutFile $temp -UseBasicParsing -TimeoutSec 120
    $item = Get-Item -LiteralPath $temp
    $hash = (Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash.ToUpperInvariant()
    if ($item.Length -ne $expectedSize) { throw "Published APK size mismatch. Expected $expectedSize; got $($item.Length)." }
    if ($hash -ne $expectedSha256) { throw "Published APK SHA256 mismatch. Expected $expectedSha256; got $hash." }
    $signature = & $apksigner verify --verbose --print-certs $temp 2>&1
    if ($LASTEXITCODE -ne 0) { throw 'Published APK signature verification failed.' }
    $match = [regex]::Match(($signature -join [Environment]::NewLine), '(?i)certificate SHA-256 digest:\s*([0-9a-f]{64})')
    if (-not $match.Success -or $match.Groups[1].Value.ToUpperInvariant() -ne $expectedSigner) { throw 'Published APK signer does not match the production certificate.' }
    Write-Host 'PUBLISHED_ANDROID_APK_VERIFIED'
    Write-Host "URL: $publicUrl"
    Write-Host "Size: $($item.Length) bytes"
    Write-Host "SHA256: $hash"
    Write-Host "Signer: $expectedSigner"
    Write-Host 'Android release is already deployed; no GitHub Actions or paid workflow is used.'
} finally { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
