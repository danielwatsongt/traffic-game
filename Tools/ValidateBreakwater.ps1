[CmdletBinding()]
param(
    [string]$Player,
    [ValidateRange(5,3600)] [int]$Seconds = 600,
    [int]$TrafficSeed = 197,
    [switch]$Endurance,
    [switch]$ParkingWave,
    [switch]$WindowsOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $run = Join-Path $root ("Logs/Breakwater-" + (Get-Date -Format "yyyyMMdd-HHmmss-fff"))
    New-Item -ItemType Directory -Path $run | Out-Null
    Write-Output "Evidence directory $run"
    git rev-parse HEAD | Set-Content (Join-Path $run 'base.txt')
    git status --short | Add-Content (Join-Path $run 'base.txt')
    $failures = [System.Collections.Generic.List[string]]::new()
    function Invoke-BreakwaterProbe([string]$Name,[string[]]$Options) {
        $log = Join-Path $run "$Name.log"
        & dotnet "$run/bin/TrafficBench.dll" --breakwater --traffic-seed $TrafficSeed @Options | Tee-Object -FilePath $log
        if ($LASTEXITCODE -ne 0) { $failures.Add($Name) }
    }
    if (-not $WindowsOnly) {
        dotnet build Tools/TrafficBench -c Release -o "$run/bin"
        if ($LASTEXITCODE -ne 0) { throw 'TrafficBench failed to compile' }
        Invoke-BreakwaterProbe 'publish' @('--publish-world',"$run/package")
        foreach ($probe in 'breakwater-world','breakwater-rail','breakwater-freeways','breakwater-guides','priority-checks','curb-checks','matrix-checks') {
            Invoke-BreakwaterProbe $probe @("--$probe")
        }
        foreach ($density in 3000,5000,10000) {
            Invoke-BreakwaterProbe "freight-$density" @('--freight-checks','--density',$density,'--seconds',60)
            Invoke-BreakwaterProbe "traffic-$density" @('--active-matrix',$density,'--seconds',$Seconds,'--replay')
            if ($Endurance) {
                Invoke-BreakwaterProbe "hour-$density" @('--active-matrix',$density,'--seconds',3600,'--drain-seconds',300)
            }
        }
        if ($ParkingWave) {
            Invoke-BreakwaterProbe 'garage-release' @('--breakwater-parking','--density',3000,'--wave','--seconds',7200)
            Invoke-BreakwaterProbe 'households' @('--breakwater-parking','--density',3000,'--seconds',3600)
        }
    } elseif (!$Player) {
        throw 'Supply a Windows player when selecting WindowsOnly.'
    }
    if ($Player) {
        $exe = (Resolve-Path -LiteralPath $Player).Path
        'probe,pid,peakWorkingSetBytes,elapsedMs' | Set-Content (Join-Path $run 'working-set.csv')
        Get-FileHash -LiteralPath $exe | Out-File (Join-Path $run 'player.txt')
        function Invoke-BreakwaterPlayer([string]$Name,[string]$Options) {
            $log = Join-Path $run "$Name.log"
            $arguments = "-breakwater -screen-width 2564 -screen-height 990 -screen-fullscreen 0 -commute-traffic-seed $TrafficSeed $Options -logFile `"$log`""
            $proc = Start-Process -FilePath $exe -WindowStyle Hidden -ArgumentList $arguments -PassThru
            $timer = [System.Diagnostics.Stopwatch]::StartNew()
            [long]$peak = 0
            while (!$proc.WaitForExit(500)) {
                if ($timer.Elapsed.TotalSeconds -gt [Math]::Max(600, $Seconds * 3)) {
                    throw "$Name timed out. Check PID $($proc.Id) and $log before retrying."
                }
                $proc.Refresh()
                if (!$proc.HasExited) { $peak = [Math]::Max($peak, $proc.PeakWorkingSet64) }
            }
            "$Name,$($proc.Id),$peak,$($timer.ElapsedMilliseconds)" | Add-Content (Join-Path $run 'working-set.csv')
            if ($proc.ExitCode -ne 0 -or !(Test-Path $log)) { $failures.Add($Name); return }
            $lines = Get-Content $log
            if ($lines -match 'Exception:|failures=[1-9]|problems=[1-9]') { $failures.Add($Name) }
            $required = @{
                streets = 'BREAKWATER street audit .*failures=0'
                work = 'WORKPLACE PASS '
                rail = 'BREAKWATER rail audit problems=0 gates=9'
                coast = 'BREAKWATER coast audit .*recoveries=4/4 failures=0'
            }
            if ($required.ContainsKey($Name) -and !($lines -match $required[$Name])) {
                $failures.Add("$Name missing success marker")
            }
            if ($Name -like 'play-*') {
                $summary = $lines | Where-Object { $_ -like 'AUDIT directorStarts=*' } | Select-Object -Last 1
                Write-Output $summary
                if ($summary -notmatch 'seconds=([0-9.]+) active=' -or [double]$Matches[1] -lt $Seconds) {
                    $failures.Add("$Name missing final sample")
                }
                if ($summary -notmatch 'runSeconds=([0-9.]+) minActive=(\d+) belowTargetTicks=0\b') {
                    $failures.Add("$Name missing census or under target")
                } elseif ([double]$Matches[1] -gt $Seconds * 1.02 -or [int]$Matches[2] -lt $density) {
                    $failures.Add("$Name slower than real time or under target")
                }
            }
        }
        Invoke-BreakwaterPlayer 'streets' '-batchmode -nographics -commute-street-audit -commute-audit 5 -commute-density 0'
        Invoke-BreakwaterPlayer 'rail' '-batchmode -nographics -commute-rail-check'
        Invoke-BreakwaterPlayer 'coast' '-batchmode -nographics -commute-coast-check'
        Invoke-BreakwaterPlayer 'work' '-batchmode -nographics -commute-lot-check'
        foreach ($density in 3000,5000,10000) {
            Invoke-BreakwaterPlayer "play-$density" "-commute-density $density -commute-audit $Seconds"
        }
    }
    if ($failures.Count) { throw "Review failed probes in $run - $($failures -join ', ')" }
} finally {
    Pop-Location
}
