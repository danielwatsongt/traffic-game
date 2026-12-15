# Evidence · Sprint 3.4

This is the initial review build. See [owner QA results](owner-qa.md) for the subsequent traffic, routing, parking, farm and geometry changes on PR #88.

Tested on Windows, Ryzen 9 5950X, RTX 3070 Ti, Unity 6000.6.12f1. The archived main control was 5964755. The preserved Sprint 3 review executable provided the player baseline. Results below separate simulation, physical drives and rendering. Logs are local under Logs in the epic worktree. These are automated observations, with human QA pending.

## Director disabled

Each of 18 virtual commute trials ran 1,800 s plus 50 s after the test interval. All recorded zero jumps over the existing fixture threshold (2.6 m/tick), illegal transitions, active powers and reservations at the end. These probes drive the observation point. They do not steer a physical vehicle. The table shows network journeys completed during the measured interval, excluding warm-up and the last 50 s.

| Traffic seed | Route | 1,000 | 3,000 | 5,000 |
|---|---|---:|---:|---:|
| 197 | Arterial | 3,151 | 5,883 | 7,519 |
| 197 | Freeway | 3,171 | 5,967 | 7,605 |
| 197 | Backroads | 3,073 | 5,866 | 7,405 |
| 311 | Arterial | 3,061 | 5,747 | 7,350 |
| 311 | Freeway | 3,122 | 5,917 | 7,550 |
| 311 | Backroads | 3,186 | 5,872 | 7,496 |

The seed-197 survey compared all 307 original road centerlines point for point. No centerline changed. All 238 nodes reachable both ways, 782 lanes, 53 regional movement checks, zero centerline clearance failures. Freeway grade p95 1.5%, maximum 2.0%. Routing benchmark with 3,000 active cars, 47 warm fastest-route queries, p50 1.44 ms and p95 1.85 ms. All three initial preference searches plus report took 16.07 ms.

## Rail and traffic

Two independent 7,200 s service trials, each repeated from a clean start, matched at every checked tick. Seeds 197 and 311 produced 20 and 21 passing-loop meets. The stress case included simultaneous 45 s downstream holds, manual requests, followers and shortened service intervals. Isolated tests exercised committed cars, blocked exits, rejoin, warning, queues and release across all 28 affected lanes. Snapshot tests covered a future warning, partial legs, lane changes, downstream traffic, stale reporting and post-crossing ETA. The traffic suite also reproduces and prevents two pre-existing stranded approaches and a visible trip extension failure.

A separate traffic run watched cars stopped for more than half a second within 100 m upstream during closures. At the end of each run, demand stopped and rail continued until the original tracked queue cleared. Drain is elapsed time after demand stopped. This measure excludes new arrivals and unrelated queues elsewhere. All four runs finished with zero tracked cars pending and no simulated NPC overlapping a train.

| Seed / traffic | Seconds | Journeys | Peak simultaneous gates | Drain (s) |
|---|---:|---:|---:|---:|
| 197 / 1,000 | 1,800 | 3,458 | 4 | 0 |
| 197 / 3,000 | 1,800 | 6,656 | 4 | 9.1 |
| 197 / 5,000 | 1,800 | 8,602 | 4 | 411.1 |
| 311 / 5,000, pressure | 7,200 | 26,694 | 5 | 333.1 |

With nominal service at 5k, the longest freight closure was 48.2 s and light rail 16.2 s. The pressure trial used 780 m freight, 150 s requested freight and 90 s requested light intervals plus a following train. Longest closures were 67.0 s and 17.9 s respectively. Slow receiving traffic can outlast a gate closure by minutes. At L4 one pressure-trial vehicle took 791.2 s to clear. The longest network stop sampled at ten-minute intervals was 994.3 s at lane 594, following another vehicle. This remains a congestion and balancing risk. These tests show eventual release in the observed cases, not a proof of deadlock freedom under arbitrary traffic or deliberate player obstruction.

## Matched benchmarks

Paired main and sprint Release TrafficBench runs, Freeway probe, seed 197, intensity zero, 1,800 s each. The explicit disabled-versus-zero parity check also matched. Tick times exclude the per-car verification pass. Before and after were run sequentially by density. Other validation jobs were running on this machine, so small differences should not be interpreted as exact speedups. The 50 ms simulation tick is the scheduling interval.

| Vehicles | Main p50 / p95 / p99 ms | Sprint p50 / p95 / p99 ms | Main → sprint journeys |
|---|---|---|---|
| 1,000 | 0.546 / 0.745 / 1.335 | 0.541 / 0.766 / 1.459 | 3,020 → 3,171 |
| 3,000 | 1.782 / 2.079 / 2.695 | 1.796 / 2.226 / 2.847 | 5,825 → 5,967 |
| 5,000 | 3.155 / 4.270 / 5.238 | 3.295 / 4.265 / 5.370 | 7,261 → 7,605 |

Schedules add interruptions and redistribute queues. Fixing stranded lane choices also changes downstream congestion. The paired differences reflect both effects. Other checks passed for all 15 population/intensity combinations, all 12 existing Director powers individually at 240 s, the seed-311 180 s replay and zero-versus-disabled parity. No new Director powers.

## Windows player

Thirty-minute physical observer audits ran at the central node with Director disabled and accelerated physics. The 1k and 3k rows are the initial integrated validation build. The 5k row reran on the corrected ramp build. Wall time depends on concurrent validation, so compare simulated outcomes. All rows below had zero unsupported vehicles, elevation mismatches over 0.30 m, proxy errors, visible removals and incidents. Maximum stop is the current longest stop at the final sample.

| NPCs | Journeys | Stopped | Max stop s | Max height error m | Managed MiB |
|---|---:|---:|---:|---:|---:|
| 1,000 | 3,358 | 139 | 42.0 | 0.124 | 41 |
| 3,000 | 6,198 | 654 | 87.3 | 0.130 | 40 |
| 5,000 | 7,898 | 1,855 | 279.0 | 0.130 | 42 |

The 3k Sprint 3 control reproduced the 1,783.7 s maximum stop and 6,127 journeys. The first sprint 5k run exposed a 0.84 m elevation mismatch on lane 577 near (386.5, 365.5). A descending ramp shoulder overlapped the freeway lane. The local shoulder taper cleared 714 freeway and 417 ramp samples and the repeated full 5k audit. Solid underside collision is limited to the treated bridges and rail overpasses so existing overlapping interchange noses remain driveable.

Rendered Windows 1× observer, 2564 × 990, 60 s, downtown node 70. The frame sample is a rolling window of up to 2,048 frames. These are rendered player runs with the window hidden. They do not establish subjective responsiveness. The 5k camera included roughly 1,540 visible vehicles. Its p95 rose about 13% and warrants attention on slower hardware. The simulation p95 stayed below the plan's 10% regression trigger at all three densities.

| NPCs | Main player p95 ms | Sprint player p95 ms |
|---:|---:|---:|
| 1,000 | 8.69 | 8.70 |
| 3,000 | 16.96 | 17.38 |
| 5,000 | 25.06 | 28.34 |

The first 5k rendering pair exceeded the 10% investigation threshold. Repeating at the same node, camera, settings and density gave 29.72 ms main and 26.92 ms review. Both pairs had 1,545 and 1,541 visible vehicles respectively. These pairs do not establish a repeatable slowdown or a speedup. The busiest downtown scene consistently had the highest frame cost. Debug-open frame cost and interactive driving feel still need owner review.

### Collision fixtures

Seed 197 street audit measured 224 curbside cars, 43 driveway cars, two rock cuts, 458 bridge parapet pieces, two abutments, 98 storefronts, 64 planters, 34 patio walls and 108 fence rails. There were 54,375 lane samples and 226 road parapet joint checks with zero failures after fixing unintended interchange underside collisions.

The rail fixture checked static track clearance, entries, both rail bridges, 13,052 edge rays and 28 stationary proxy hulls under closed arms. Both four-car light sets reversed without rearranging rigidbodies. The player drove 6.7 m and 5.2 m in the short powered probes on smooth slab and ballast respectively. Both scheduled impacts and voluntary recoveries occurred. The navigator identified L4 approximately 235 m from the light bridge test point and H3 approximately 2,453 m from the freight test point.

For the additional NPC request a real rear impact first transferred momentum. The fixture then set a repeatable 1.6 m offset, 42° yaw and blocked both ends for 7 s. After release the driver backed, steered forward and rejoined once. Maximum lateral travel per physics step rounded to 0.0000 m, final center error 0.06 m, heading 358.3°. The local planner can leave blocked or overturned vehicles displaced indefinitely.

### Live drives

The physical route driver operates the Windows player's controls. Its traffic encounters and lane choices differ from the zero-traffic GPS map and from the virtual benchmark. The time limit of the harness is independent of the 900 s game deadline. The Impact2 build includes the NPC change. RoadCheck also includes the final shoulder-matching and clearance-query correction.

| Route | World / cars / Director | Outcome |
|---|---|---|
| Freeway | 197 / 1,000 / off | Arrived at 626.7 s, one incident and one recovery. |
| Freeway | 197 / 1,000 / 100 | Arrived at 576.2 s. No incidents. |
| Arterial | 197 / 1,000 / off | Stalled at 2,243 m after impact. A displaced car ahead and traffic behind left no automatic escape. The road was supported at all three probes. |
| Arterial | 311 / 1,000 / off | Arrived at 649.0 s after one incident and one recovery. |
| Arterial | 197 / 500 / off | Arrived at 724.3 s in RoadCheck. One incident and one recovery. |
| Backroads | 197 / 1,000 / off | Timed out while moving at 4,963 m after waiting on lane 22. The longer repeat reached Work at 1,357.8 s, after the deadline. |
| Backroads | 311 / 1,000 / off | Timed out at 6,781 m at 1,100 s. Still moving at 16.2 m/s. |
| Arterial and Backroads | 197 / 0 / off | Arrived at 540.1 s and 756.9 s with natural trains and no incidents. |

The Sprint 3 driver itself previously stalled on Freeway at 2,907 m and on Backroads at 1,581 m with zero intensity. The new tests establish physical connectivity, including successful traffic runs on each route. They do not guarantee every automated run will finish or win.

### Test history

The first PlayMode run had four failures caused by a non-unit BoxCast direction in the new static access probe. Normalized the cast, separated its travel distance and tested against the nearest lane on the same undivided pavement. The Windows rerun passed H3 in both directions, including the far shoulder. The 3,000-car restart smoke passed both phases with 2,997 active at the final sample. Independent reviews covered reservations, traffic and ETA, physical joins and train continuity, GPS recovery, and the new NPC impact controller. The final source review reported no merge-blocking defect.

### Reproduction

Run from the epic worktree in PowerShell. Preserve the Early executable. Use unique log names for additional runs. Unity Editor import, builds and tests must use the project one at a time. The review player was copied from the verified RoadCheck output with all 183 files hash-matched.

```powershell
dotnet build Tools/TrafficBench -c Release
$dll = 'Tools/TrafficBench/bin/Release/net8.0/TrafficBench.dll'
foreach ($flag in '--world-only','--layout-audit','--movements','--intersection-review','--routing-bench','--rail-service-checks') {
    dotnet $dll --sprint-2 $flag
}
foreach ($d in 1000,3000,5000) {
    dotnet $dll --sprint-2 --infrastructure --density $d --seconds 1800
    dotnet $dll --sprint-2 --director-review --intensity 0 --density $d --probe-choice 1 --seconds 1800
    foreach ($seed in 197,311) {
        foreach ($route in 0,1,2) {
            dotnet $dll --sprint-2 --director-review --disabled --traffic-seed $seed --density $d --probe-choice $route --seconds 1800
        }
    }
}
dotnet $dll --sprint-2 --infrastructure --pressure --traffic-seed 311 --density 5000 --seconds 7200
dotnet $dll --sprint-2 --director-review --parity --seconds 60
dotnet $dll --sprint-2 --director-review --matrix --seconds 120
dotnet $dll --sprint-2 --director-review --solos --probe-choice 1 --seconds 240
dotnet $dll --sprint-2 --director-review --traffic-seed 311 --replay --probe-choice 2 --density 3000 --seconds 180
$exe = (Resolve-Path Builds/Sprint34-Review/BeThereInFive.exe).Path
function Invoke-InfrastructureCheck([string]$Name,[string]$Flags) {
    $run = Start-Process $exe -ArgumentList "-batchmode -nographics -screen-width 2564 -screen-height 990 -logFile $pwd/Logs/$Name.log $Flags" -PassThru -Wait -WindowStyle Hidden
    Write-Output "$Name exit $($run.ExitCode)"
}
Invoke-InfrastructureCheck replay-incident '-commute-incident-audit'
Invoke-InfrastructureCheck replay-rail '-commute-rail-check -commute-street-audit'
Invoke-InfrastructureCheck replay-smoke '-commute-smoke -commute-smoke-density 3000'
Invoke-InfrastructureCheck replay-audit '-commute-audit 1800 -commute-density 5000 -commute-time 50'
Invoke-InfrastructureCheck replay-backroads '-commute-drive 2 -commute-limit 1800 -commute-density 1000 -commute-time 50'
```

For rendered measurements omit -batchmode and -nographics, keep 2564 × 990 windowed, use -commute-audit 60 -commute-time 1 -commute-node 70 and specify population. For the existing Director add -commute-director -commute-intensity 100. Verify the audit summaries in addition to exit status. Unity tests use the EditMode and PlayMode commands in Tools/Validate.ps1.

Evidence files include final-EditMode.xml, final-PlayMode.xml, rail4.log, finalimpact.log, finalsmoke.log, ramp5000.log, drive0–2.log, backlong.log, held0.log, held2.log, director1.log, arterial500.log, drain*.txt, soak2.txt, trial-*.txt, matrix.txt, replay.txt, solos.txt, parity.txt and bench-*.txt. The rail audit samples player-width clearance and collisions directly. Its H3 GPS check feeds synthetic body poses to the real Windows physics clearance provider. Owner driving review remains important for handling, visible joins, legibility and balance.

## Final Unity result

On 32cb7b4 the final rerun passed **101/101 EditMode and 24/24 PlayMode** with zero skipped. The Windows player uses the same runtime sources. The final F10 keyboard assertion only affects tests. The review build rechecked rail access in the physically supported frontage, both directions of wrong-lane travel, gate and train collision geometry, and the voluntary recovery path. The independent integration reviewer found no remaining merge blocker. Owner approval is still required.
