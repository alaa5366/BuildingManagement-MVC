[CmdletBinding()]
param([string]$Destination = (Join-Path $PSScriptRoot '..\App_Data\tessdata'))
$ErrorActionPreference = 'Stop'

function Get-Sha256Hex([string]$Path) {
    $stream = [System.IO.File]::OpenRead($Path)
    try {
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try { return ([System.BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '') }
        finally { $sha.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Get-HttpStatusCode($ErrorRecord) {
    $response = $ErrorRecord.Exception.Response
    if ($null -eq $response) { return $null }
    try { return [int]$response.StatusCode } catch {}
    try { return [int]$response.Status } catch {}
    return $null
}

function Test-RetryableDownloadError($ErrorRecord) {
    $status = Get-HttpStatusCode $ErrorRecord
    if ($null -ne $status) { return ($status -in 408, 429 -or $status -ge 500) }

    $exception = $ErrorRecord.Exception
    while ($null -ne $exception) {
        if ($exception -is [System.Net.WebException]) {
            return ($exception.Status -in @(
                [System.Net.WebExceptionStatus]::Timeout,
                [System.Net.WebExceptionStatus]::NameResolutionFailure,
                [System.Net.WebExceptionStatus]::ProxyNameResolutionFailure,
                [System.Net.WebExceptionStatus]::ConnectFailure,
                [System.Net.WebExceptionStatus]::ConnectionClosed,
                [System.Net.WebExceptionStatus]::ReceiveFailure,
                [System.Net.WebExceptionStatus]::SendFailure
            ))
        }
        if ($exception -is [System.Net.Http.HttpRequestException] -or
            $exception -is [System.IO.IOException]) { return $true }
        $exception = $exception.InnerException
    }
    return $false
}

function Invoke-DownloadWithRetry([string]$Uri, [string]$OutFile) {
    $maxAttempts = 5
    for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
        try {
            Invoke-WebRequest -Uri $Uri -OutFile $OutFile -UseBasicParsing
            return
        }
        catch {
            $retryable = Test-RetryableDownloadError $_
            if (-not $retryable -or $attempt -eq $maxAttempts) { throw }

            $status = Get-HttpStatusCode $_
            $delaySeconds = [Math]::Min(30, [Math]::Pow(2, $attempt))
            $retryAfter = $null
            try {
                $retryAfter = $_.Exception.Response.Headers['Retry-After']
                if ($retryAfter -match '^\d+$') {
                    $delaySeconds = [Math]::Min(60, [int]$retryAfter)
                }
            } catch {}

            Write-Warning "Transient download failure (HTTP $status / attempt $attempt of $maxAttempts). Retrying in $delaySeconds second(s)."
            Start-Sleep -Seconds ([int]$delaySeconds)
        }
    }
}

$bestCommit = 'e12c65a915945e4c28e237a9b52bc4a8f39a0cec'
$fastCommit = '87416418657359cb625c412a48b6e1d6d41c29bd'
$models = @(
    @{ Name='eng.traineddata'; Repo='tessdata_best'; Commit=$bestCommit; Hash='8280AED0782FE27257A68EA10FE7EF324CA0F8D85BD2FD145D1C2B560BCB66BA'; Subdir='' },
    @{ Name='ara.traineddata'; Repo='tessdata_best'; Commit=$bestCommit; Hash='AB9D157D8E38CA00E7E39C7D5363A5239E053F5B0DBDB3167DDE9D8124335896'; Subdir='' },
    @{ Name='osd.traineddata'; Repo='tessdata_best'; Commit=$bestCommit; Hash='9CF5D576FCC47564F11265841E5CA839001E7E6F38FF7F7AACF46D15A96B00FF'; Subdir='' },
    @{ Name='eng.traineddata'; Repo='tessdata_fast'; Commit=$fastCommit; Hash='7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2'; Subdir='fast' },
    @{ Name='ara.traineddata'; Repo='tessdata_fast'; Commit=$fastCommit; Hash='E3206D3DC87FD50C24A0FB9F01838615911D25168F4E64415244B67D2BB3E729'; Subdir='fast' }
)

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
foreach ($model in $models) {
    $targetDir = if ($model.Subdir) { Join-Path $Destination $model.Subdir } else { $Destination }
    New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
    $target = Join-Path $targetDir $model.Name
    if (Test-Path $target) {
        $existing = Get-Sha256Hex -Path $target
        if ($existing -eq $model.Hash) { continue }
        throw "Existing Tesseract model hash mismatch: $target"
    }

    $url = "https://raw.githubusercontent.com/tesseract-ocr/$($model.Repo)/$($model.Commit)/$($model.Name)"
    $temporary = "$target.download"
    try {
        if (Test-Path $temporary) { Remove-Item -LiteralPath $temporary -Force }
        Invoke-DownloadWithRetry -Uri $url -OutFile $temporary
        $actual = Get-Sha256Hex -Path $temporary
        if ($actual -ne $model.Hash) {
            throw "SHA-256 mismatch for $url. Expected $($model.Hash), received $actual"
        }
        Move-Item -LiteralPath $temporary -Destination $target
        Write-Host "Restored verified Tesseract model: $($model.Subdir)/$($model.Name)"
    }
    finally {
        if (Test-Path $temporary) { Remove-Item -LiteralPath $temporary -Force }
    }
}

$fastOsd = Join-Path (Join-Path $Destination 'fast') 'osd.traineddata'
$bestOsd = Join-Path $Destination 'osd.traineddata'
if (-not (Test-Path $fastOsd)) { Copy-Item -LiteralPath $bestOsd -Destination $fastOsd }
if ((Get-Sha256Hex -Path $fastOsd) -ne $models[2].Hash) { throw 'Fast OSD model hash mismatch.' }
