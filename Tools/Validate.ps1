param(
    [string]$Unity = "$env:ProgramFiles/Unity/Hub/Editor/6000.6.12f1/Editor/Unity.exe",
    [switch]$Build
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot

function Invoke-CheckedProcess($Executable, $Arguments) {
    $Process = Start-Process -FilePath $Executable -ArgumentList $Arguments `
        -WorkingDirectory $Root -WindowStyle Hidden -PassThru -Wait
    if ($Process.ExitCode -ne 0) {
        throw "Process exited with code $($Process.ExitCode): $Executable $Arguments"
    }
}

Push-Location $Root
try {
    New-Item -ItemType Directory -Path Logs -Force | Out-Null
    $EditorArgs = "-batchmode -nographics -projectPath ""$Root"""
    Invoke-CheckedProcess $Unity "$EditorArgs -runTests -testPlatform EditMode -testResults Logs/edit-tests.xml -logFile Logs/edit-tests.log"
    Invoke-CheckedProcess $Unity "$EditorArgs -runTests -testPlatform PlayMode -testResults Logs/play-tests.xml -logFile Logs/play-tests.log"
    dotnet run --project Tools/TrafficBench -c Release
    if ($LASTEXITCODE -ne 0) { throw "Headless benchmark failed: $LASTEXITCODE" }
    dotnet run --no-build --project Tools/TrafficBench -c Release -- --sprint-2 --layout-audit
    if ($LASTEXITCODE -ne 0) { throw "Regional layout audit failed: $LASTEXITCODE" }
    if ($Build) {
        Invoke-CheckedProcess $Unity "$EditorArgs -quit -executeMethod Commute.Editor.CommuteBuild.Windows -logFile Logs/build.log"
        Invoke-CheckedProcess "$Root/Builds/BeThereInFive/BeThereInFive.exe" '-commute-smoke -batchmode -nographics -logFile Logs/player-smoke.log'
    }
} finally {
    Pop-Location
}

