[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$expectedSha256 = 'B1243D390EA3EB29D01043B1FD9F98E187BCE153B89BD0DEEE9E4D84DD1772D2'
$expectedSize = 19566260L
$expectedSigner = '50AB862E39808A2CCFBA156B362C5DA132B7D006CD4D3C5C6119641EE08A12C3'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$apk = Join-Path $repoRoot 'wwwroot\downloads\android\BuildingManagement-latest.apk'
if (-not (Test-Path -LiteralPath $apk -PathType Leaf)) { throw "Web root APK is missing: $apk" }
$item = Get-Item -LiteralPath $apk
$hash = (Get-FileHash -LiteralPath $apk -Algorithm SHA256).Hash.ToUpperInvariant()
if ($item.Length -ne $expectedSize) { throw "Web root APK size mismatch. Expected $expectedSize; got $($item.Length)." }
if ($hash -ne $expectedSha256) { throw "Web root APK SHA256 mismatch. Expected $expectedSha256; got $hash." }
$sdk = $env:ANDROID_HOME
if (-not $sdk) { $sdk = $env:ANDROID_SDK_ROOT }
if (-not $sdk) {
    $sdk = @(
        (Join-Path $env:LOCALAPPDATA 'Android\Sdk'),
        'C:\Program Files (x86)\Android\android-sdk',
        'C:\Android\Sdk'
    ) | Where-Object { Test-Path (Join-Path $_ 'build-tools') } | Select-Object -First 1
}
if (-not $sdk) { throw 'Android SDK is required to verify the APK signature.' }
if (-not $env:JAVA_HOME -or -not (Test-Path (Join-Path $env:JAVA_HOME 'bin\java.exe'))) {
    $bundledJdk = Get-ChildItem (Join-Path $sdk 'openjdk') -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending | Select-Object -First 1
    if ($bundledJdk) { $env:JAVA_HOME = $bundledJdk.FullName }
}
$buildTools = Get-ChildItem (Join-Path $sdk 'build-tools') -Directory | Sort-Object { [version]($_.Name -replace '-.*$','') } -Descending | Select-Object -First 1
if (-not $buildTools) { throw 'Android SDK build-tools not found.' }
$apksigner = Join-Path $buildTools.FullName 'apksigner.bat'
$signature = & $apksigner verify --verbose --print-certs $apk 2>&1
if ($LASTEXITCODE -ne 0) { throw 'Web root APK signature verification failed.' }
$match = [regex]::Match(($signature -join [Environment]::NewLine), '(?i)certificate SHA-256 digest:\s*([0-9a-f]{64})')
if (-not $match.Success -or $match.Groups[1].Value.ToUpperInvariant() -ne $expectedSigner) { throw 'Web root APK signer does not match the production certificate.' }
Write-Host 'WEBROOT_ANDROID_APK_VERIFIED'
Write-Host "File: $apk"
Write-Host "Size: $($item.Length) bytes"
Write-Host "SHA256: $hash"
Write-Host "Signer: $expectedSigner"
Write-Host 'This exact APK is included in the MVC Web Deploy package.'
