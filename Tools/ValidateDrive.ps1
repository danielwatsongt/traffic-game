
param(
    [ValidateSet('arterial', 'freeway', 'backroads', 'curb', 'audit', 'movement')]
    [string]$Route,
    [ValidateRange(0, 10000)]
    [int]$Density = 300,
    [ValidateRange(1, 100)]
    [int]$TimeScale = 10,
    [switch]$Headless,
    [switch]$NoCaptures,
    [switch]$Manual,
    [switch]$Director,
    [switch]$Breakwater,
    [switch]$Sprint0,
    [switch]$Sprint1,
    [ValidateRange(0, 99)]
    [int]$Movement,
    [switch]$Reverse,
    [int]$WorldSeed = 197,
    [ValidateRange(10, 15)]
    [int]$CityBlocks = 13,
    [switch]$UnderDeck,
    [ValidateRange(0, 3660)]
    [int]$TimeoutSeconds,
    [ValidateRange(5, 3600)]
    [int]$AuditSeconds = 1800,
    [ValidateRange(0, 10000)]
    [int]$AuditNode = 36,
    [ValidateRange(60, 3600)]
    [int]$SimSeconds = 1100,
    [ValidateRange(20, 1800)]
    [int]$StallSeconds = 180,
    [string]$Player
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
if (!$Player) { $Player = Join-Path $Root 'Builds/BeThereInFive/BeThereInFive.exe' }
$Player = (Resolve-Path -LiteralPath $Player).Path
$Mode = if ($Manual -or $TimeScale -gt 1) { 'manual' } else { 'unity' }
$Case = "$Route-$Density-$Mode-$TimeScale"
if ($Route -eq 'audit') { $Case += "-node$AuditNode-${AuditSeconds}s" }
elseif ($SimSeconds -ne 1100 -or $StallSeconds -ne 180) { $Case += "-limit$SimSeconds-stall$StallSeconds" }
if ($Route -eq "movement") { $Case += "-$Movement" }
if ($Headless) { $Case += '-headless' }
if ($Sprint0) { $Case += "-sprint0" }
elseif ($Sprint1) { $Case += "-sprint1" }
elseif ($WorldSeed -ne 197 -or $CityBlocks -ne 13) { $Case += "-world$WorldSeed-b$CityBlocks" }
if ($Reverse) { $Case += "-reverse" }
if ($Director) { $Case += '-director' }
if ($UnderDeck) { $Case += '-underdeck' }
$Captures = Join-Path $Root "Builds/DriveValidation/$Case"
$Log = Join-Path $Root "Logs/drive-$Case.log"
New-Item -ItemType Directory -Force -Path $Captures, (Split-Path $Log) | Out-Null
$Choice = @{ arterial = 0; freeway = 1; backroads = 2; curb = 0; audit = 0 }[$Route]
$Scenario = if ($Route -eq 'audit') { @('-commute-audit', $AuditSeconds, '-commute-node', $AuditNode) }
    elseif ($Route -eq "movement") { @('-commute-movement', $Movement, '-commute-limit', $SimSeconds, '-commute-stall', $StallSeconds) }
    else { @('-commute-drive', $Choice, '-commute-limit', $SimSeconds, '-commute-stall', $StallSeconds) }
$Arguments = $Scenario + @( '-commute-density', $Density, '-commute-time', $TimeScale,
    '-commute-method', $Mode, '-screen-fullscreen', '0',
    '-screen-width', '1280', '-screen-height', '720', '-logFile', ('"{0}"' -f $Log)
)
if ($Headless) { $Arguments += @('-batchmode', '-nographics') }
else {
    $Arguments += '-force-d3d11'
    if (!$NoCaptures) { $Arguments += @('-commute-captures', ('"{0}"' -f $Captures)) }
}
if ($Breakwater) { $Arguments += '-breakwater' }
if ($Sprint0) { $Arguments += '-commute-sprint-0' }
else {
    if ($Sprint1) { $Arguments += '-commute-sprint-1' }
    $Arguments += @('-commute-world-seed', $WorldSeed, '-commute-city-blocks', $CityBlocks)
}
if ($Reverse) { $Arguments += "-commute-reverse" }
if ($Route -eq 'curb') { $Arguments += '-commute-curb' }
if ($Director) { $Arguments += '-commute-director' }
if ($UnderDeck) { $Arguments += '-commute-underdeck' }
if (!$TimeoutSeconds) { $TimeoutSeconds = if ($Route -eq 'audit') { $AuditSeconds + 60 } elseif ($TimeScale -eq 1) { $SimSeconds + 60 } else { 240 } }
$Process = Start-Process -FilePath $Player -ArgumentList $Arguments -WorkingDirectory (Split-Path $Player) -WindowStyle Hidden -PassThru
$PeakWorkingSet = 0L
$Deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
while (!$Process.WaitForExit(500)) {
    if ($Route -eq 'audit') {
        $Process.Refresh()
        try { $PeakWorkingSet = [Math]::Max($PeakWorkingSet, $Process.PeakWorkingSet64) }
        catch [System.InvalidOperationException] { }
    }
    if ([DateTime]::UtcNow -ge $Deadline) {
        Stop-Process -Id $Process.Id -ErrorAction SilentlyContinue
        throw "Drive timed out. See $Log"
    }
}
if ($Route -eq 'audit') {
    Add-Content -LiteralPath $Log -Value ("AUDIT processPeakWorkingSetMiB={0:F1}" -f ($PeakWorkingSet / 1MB))
}
Select-String -LiteralPath $Log -Pattern '^DRIVE|^AUDIT|Exception:'
exit $Process.ExitCode
