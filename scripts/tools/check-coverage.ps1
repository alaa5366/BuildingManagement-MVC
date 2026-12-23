param(
    [Parameter(Mandatory = $true)][string]$Path,
    [double]$Minimum = 64.5
)

# Fails the build when line coverage drops below the floor.
# The floor is a ratchet: raise it as tests are added (the long-term target is 80%).
$ErrorActionPreference = 'Stop'

if (-not (Test-Path $Path)) {
    Write-Error "Coverage report not found: $Path"
    exit 1
}

[xml]$report = Get-Content -Path $Path
$rate = [double]$report.coverage.'line-rate' * 100

if ($rate -lt $Minimum) {
    Write-Error ("Line coverage {0:N2}% is below the required floor of {1:N2}%." -f $rate, $Minimum)
    exit 1
}

Write-Host ("Line coverage {0:N2}% meets the floor of {1:N2}%." -f $rate, $Minimum)
