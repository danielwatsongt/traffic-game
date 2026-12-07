
param(
    [ValidateSet('arterial', 'freeway', 'backroads', 'curb')]
    [string]$Route,
    [ValidateRange(0, 1000)]
    [int]$Density = 300,
    [ValidateRange(1, 100)]
    [int]$TimeScale = 10,
    [switch]$Headless,
    [switch]$NoCaptures,
    [switch]$Manual,
    [ValidateRange(0, 1800)]
    [int]$TimeoutSeconds,
    [string]$Player
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
if (!$Player) { $Player = Join-Path $Root 'Builds/FirstCommute/FirstCommute.exe' }
$Player = (Resolve-Path -LiteralPath $Player).Path
$Mode = if ($Manual -or $TimeScale -gt 1) { 'manual' } else { 'unity' }
$Case = "$Route-$Density-$Mode-$TimeScale"
if ($Headless) { $Case += '-headless' }
$Captures = Join-Path $Root "Builds/DriveValidation/$Case"
$Log = Join-Path $Root "Logs/drive-$Case.log"
New-Item -ItemType Directory -Force -Path $Captures, (Split-Path $Log) | Out-Null
$Choice = @{ arterial = 0; freeway = 1; backroads = 2; curb = 0 }[$Route]
$Arguments = @(
    '-commute-drive', $Choice, '-commute-density', $Density, '-commute-time', $TimeScale,
    '-commute-method', $Mode, '-screen-fullscreen', '0',
    '-screen-width', '1280', '-screen-height', '720', '-logFile', ('"{0}"' -f $Log)
)
if ($Headless) { $Arguments += @('-batchmode', '-nographics') }
else {
    $Arguments += '-force-d3d11'
    if (!$NoCaptures) { $Arguments += @('-commute-captures', ('"{0}"' -f $Captures)) }
}
if ($Route -eq 'curb') { $Arguments += '-commute-curb' }
$Process = Start-Process -FilePath $Player -ArgumentList $Arguments -WorkingDirectory (Split-Path $Player) -WindowStyle Hidden -PassThru
if (!$TimeoutSeconds) { $TimeoutSeconds = if ($TimeScale -eq 1) { 1250 } else { 240 } }
if (!$Process.WaitForExit($TimeoutSeconds * 1000)) {
    Stop-Process -Id $Process.Id
    throw "Drive timed out. See $Log"
}
Select-String -LiteralPath $Log -Pattern '^DRIVE|Exception:'
exit $Process.ExitCode
