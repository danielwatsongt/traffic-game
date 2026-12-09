param(
    [int[]]$Movement,
    [ValidateRange(0, 5000)]
    [int]$Density = 0,
    [ValidateRange(1, 100)]
    [int]$TimeScale = 100,
    [int]$WorldSeed = 197,
    [string]$Player
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot

$Cases = dotnet run --project (Join-Path $Root 'Tools/TrafficBench') -c Release -- --sprint-2 --movements --seed $WorldSeed
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$Failures = 0
$Executed = 0
foreach ($Case in $Cases) {
    if ($Case -notmatch '^(\d+) (.+): ([\d,]+)$') { continue }
    $Index = [int]$Matches[1]
    if ($Movement.Count -and $Index -notin $Movement) { continue }
    $Name = $Matches[2]
    $Limit = if ($Name -like '*exit and rejoin') { 650 } else { 360 }
    Write-Output "Regional movement $Index $Name"
    $Executed++
    & (Join-Path $PSScriptRoot 'ValidateDrive.ps1') -Route movement -Movement $Index -Density $Density -TimeScale $TimeScale `
        -WorldSeed $WorldSeed -Player $Player -Headless -SimSeconds $Limit -StallSeconds 55
    if ($LASTEXITCODE) { $Failures++ }
}
Write-Output "Regional movement matrix: $Executed executed, $Failures failed"
if (!$Executed -or $Failures) { exit 1 }
