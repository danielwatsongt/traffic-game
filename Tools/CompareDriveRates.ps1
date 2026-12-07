
param(
    [ValidateSet('arterial', 'freeway', 'backroads', 'curb')]
    [string]$Route = 'curb',
    [ValidateRange(0, 1000)]
    [int]$Density = 0,
    [ValidateRange(1, 100)]
    [int[]]$Rates = @(1, 10, 25, 50, 100),
    [switch]$RenderBaseline
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Number = [System.Globalization.CultureInfo]::InvariantCulture
$Baseline = $null
$Rows = foreach ($Rate in @((@(1) + $Rates) | Select-Object -Unique)) {
    $Mode = if ($Rate -eq 1) { 'unity' } else { 'manual' }
    $Headless = !($Rate -eq 1 -and $RenderBaseline)
    $Case = "$Route-$Density-$Mode-$Rate"
    if ($Headless) { $Case += '-headless' }
    $Log = Join-Path $Root "Logs/drive-$Case.log"

    & "$PSScriptRoot/ValidateDrive.ps1" -Route $Route -Density $Density -TimeScale $Rate -Headless:$Headless |
        Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Drive failed at $($Rate)x. See $Log" }
    $Result = Select-String -LiteralPath $Log -Pattern '^DRIVE result ' | Select-Object -Last 1
    if (!$Result) { throw "Missing result in $Log" }
    $Fields = @{}
    foreach ($Match in [regex]::Matches($Result.Line, '(?<key>\w+)=(?<value>[^ ]+)')) {
        $Fields[$Match.Groups['key'].Value] = $Match.Groups['value'].Value
    }
    $Distance = [double]::Parse($Fields.distance, $Number)
    $Elapsed = [double]::Parse($Fields.elapsed, $Number)
    $Wall = [double]::Parse($Fields.wallSeconds, $Number)
    if ($Rate -eq 1) { $Baseline = @{ Distance = $Distance; Elapsed = $Elapsed; Wall = $Wall } }
    [pscustomobject]@{
        Requested = $Rate
        Achieved = $Fields.achieved
        Steps = [int]$Fields.steps
        SimSeconds = $Elapsed
        WallSeconds = $Wall
        DeltaMeters = [Math]::Round($Distance - $Baseline.Distance, 2)
        DeltaSimSeconds = [Math]::Round($Elapsed - $Baseline.Elapsed, 2)
        FasterThanBaseline = [Math]::Round($Baseline.Wall / $Wall, 2)
    }
}
$Rows | Format-Table -AutoSize
