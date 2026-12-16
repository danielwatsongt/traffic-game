# Sprint 3.5 · Evidence and limitations

[Owner guide](review.md) · [Signals](signals.md) · [Rail](rail.md) · [World](world.md) · [Execution](execution.md)

## What changed for a driver

The strongest repeatable results came from timing a physical obstruction and matching train service to approach time. A speed-limited queue, a legal escape and a GPS delay are distinct outcomes. The Director records reservations, starts, effective ticks, exposure, observed speed deficit during exposure, peak queue change, alternate-lane passage and a stopped-during-lost-green flag. The flag is a proxy for a possible missed cycle, since the driver might have stopped anyway. The peak ETA error is measured against the live estimate. A score based on approach speed can include the effects of hills, natural congestion or a turn. Never add these deficits together as incremental commute delay.

### Matched Windows drives

The regional Windows player supplies steering, braking and throttle from a route script. It responds to traffic but ignores traffic lights under `-commute-ignore-lights`. Each trial starts from the same seed 197, a 600-tick warmup and the same selected route. Traffic reacts differently once an intervention occurs. The script will not improvise a shoulder pass or switch routes to follow an offer. None of these results is human QA. Times are simulated seconds from start to lot entrance and successful parking. A finish above 900 s is late.

| Route and NPCs | Off · entrance / parked | 50 · entrance / parked | 100 · entrance / parked |
|---|---:|---:|---:|
| Arterial 100 | 603.0 / 631.0 | 657.9 / 692.6 | 706.1 / 736.8 |
| Arterial 300 | 623.7 / 647.0 | 763.9 / 783.0 | No finish |
| Freeway 300 | 593.1 / 618.4 | 619.4 / 656.7 | 636.8 / 671.3 |
| Freeway 1,000 | 634.7 / 658.0 | 639.4 / 664.9 | 787.1 / 826.2 |
| Backroads 300 | 742.4 / 765.8 | 741.9 / 784.5 | 824.0 / 859.4 |

At 300 vehicles, the 100 setting added 52.9 s on Freeway and 93.6 s on Backroads relative to the disabled runs. About 43.6 s and 81.6 s of those respective differences occurred before entry. At 50 on Backroads the lot accounted for the difference. No claim of statistical significance or guaranteed ordering is possible from one drive per cell.

At 300 vehicles on Arterial, the 100 run failed the 240 s progress check at 692.2 s. The controller made 14 reversing attempts, one vehicle was displaced, and two connector vehicles waited for clearance at lane 48. A follow-up at 100 vehicles used the same settings and passed at all three levels. This is an additional density, not a replacement for the failed trial. Each of the three routes has at least one demonstrated on-time win at 100.

All rows use the local QA executable, `-batchmode -nographics -noaudio -job-worker-count 2 -commute-time 50 -commute-stall 240 -commute-limit 1800 -commute-ignore-lights -commute-traffic-seed 197` with `-commute-drive 0`, `1` or `2` and the listed `-commute-density`. Enabled trials add `-commute-director -commute-intensity 50` or `100`. Each has a local log under `Logs/qa<route>-<density>-<level>-QA.log`.

**The clearest heavy Freeway comparison was at 1,000 vehicles.** At intensity 100 the car reached the lot 152.4 s later than the control and parked 168.2 s later. At 805 s the lot was full. A departure opened bay 2, selected at 810.93 s. The car parked at 826.2 s with all three physical incidents recovered. These paired runs share an input policy, although subsequent actions and incident counts diverge. Fourteen of the fifteen drives finished on time. Owner QA is still needed for freeform bypasses, fairness and fun.

For completeness, we also drove the intermediate Balance player with 1,000 vehicles on Freeway. Off reached the entrance in 630.47 s and parked in 653.8 s. At 50 the corresponding times were 675.96 and 713.1 s. At 100 the script hit the no-progress limit at 1,015.4 s, 75 m short of its planned endpoint. The log showed an incident, no physical rejoin, three vehicles waiting for connector clearance and a queue at Work. This is an unresolved risk for the fixed driving script and for players who cannot maneuver around a displaced vehicle. A timed-out run has no measured arrival or incremental delay. Collision recovery waits if boxed in. No forced teleport or automatic deletion was introduced.

One earlier Backroads run at 1,000 with lights respected completed in 859.1 s. An Arterial run at the same population took 1,519.3 s and spent several minutes in a congested turn lane. See [world checks](world.md) for neighboring lane counts. These are separate traffic observations.

## Headless evidence

- On the 400 s Freeway 197/3k legal pose replay at intensity 100, 29 powers started, 28 reached an effective interval and 22 were observed by the probe. Seven starts missed and four reservations failed. This includes guidance effects. Both stalls and the restriction reached the probe. The peak ETA error was 153.5 s. Fixed poses cannot measure physical delay.
- The twelve existing powers passed the 240 s Freeway solo sweep. Additional site-specific cases exercise the seven rail powers, the lot, animals, pedestrians, collection, filtering, police and all six ordinary drivers. These powers require appropriate routes, service state, fleet and space. A freeway without grade crossings is an intentional negative case. A separate 197/3k police solo saw 3.1 s of exposure. Tests check that Zach is absent from the ordinary roster and power registry, can be triggered explicitly, moves physically and times out.
- Delayed GPS reports pick an older truthful sample. Normal selection requires an ETA difference of at least three seconds. A forced debug request may test a smaller difference. Offer failures logged absent slower legal routes within 90 s, insufficient apparent savings, missing decision lead, repeated offers and same-corridor alternatives. Forward legality, revalidation at acceptance, expiry and the 1.5 s recalculation mask remain in force.
- The new constraint survey uses 5 m nominal sections and the same side barrier rule as the mesh, including the WestFarm opening. At seed 197, lane 22 at the Narrows ranked above an open rural stretch. The targeted fixtures on roads 182 and 186 follow a live vehicle with a simple reactive observer. The control took 14.7 s. A restriction took 28.1 s and a stall 32.5 s on either road. Taking the adjacent lane reduced both to 14.7 s. This tests timing and choice in isolation. Human drivers can escape by paths beyond the observation model.
- The 390 s Freeway solo demand trials each admitted 26 ordinary replacement trips. The original policy could lose a whole pulse to a temporary downstream blockage. Bounded retries now wait for two seconds of available space and revalidate the live route, original deadline and population limit. At seed 197/1k, 25 arrivals produced 4.25 s of exposure. At 421/3k and 311/5k, 2 and 15 arrivals respectively produced only 0.35 s each. At 197/3k none arrived during the intervention. Its queue grew by 11, which cannot be attributed to this power. Feeder acceptance alone remains a poor measure of success.

## Regression matrix

Each disabled run was 1,800 s followed by 90 s with orders cleared. Table entries are network journeys during the measured interval. All 18 probes passed with no recorded illegal transitions, jumps, active powers or residual charges. The mixed fleet, character IDs, lateral positions, walkers, trains, gates, guidance and Director decisions are included in fresh replay checks. The disabled comparison excludes the different command strings. Unity rigidbody contacts are checked separately.

| Traffic seed | Route | 1k | 3k | 5k |
|---|---|---:|---:|---:|
| 197 | Arterial | 3,148 | 5,958 | 7,336 |
| 197 | Freeway | 3,137 | 6,111 | 7,663 |
| 197 | Backroads | 3,123 | 5,836 | 7,399 |
| 311 | Arterial | 3,155 | 5,822 | 7,496 |
| 311 | Freeway | 3,194 | 6,111 | 7,745 |
| 311 | Backroads | 3,145 | 5,848 | 7,662 |

The initial 5k stress run exposed a rider stranded for almost the entire two-hour trial on lane 370. The rider now selects a follower with braking room to yield a return gap. The original case cleared within 60 s. The repeat 7,200 s, 5k seed-311 pressure run completed 26,428 journeys with zero observed train conflicts. All eight gate cohorts cleared. The longest sampled split stop was 281.6 s and the longest network stop sampled every ten minutes was 480.7 s. One tracked road user at L4 waited 861.9 s. After demand stopped, 538.1 s elapsed before the last tracked vehicle cleared. Heavy-traffic waits remain substantial.

### Matched timing

Release TrafficBench at 197, Freeway, intensity zero, 300 s per measurement. The main comparison uses Sprint 3.4's preserved benchmark with sources identical to merge 1491d95. The additional drain interval is excluded. Windows and other validation jobs ran concurrently. Measurements are for the 50 ms simulation tick, not a rendered frame. Values are p50 / p95 / p99 in milliseconds.

| Population | Main | Sprint 3.5 | Main → sprint journeys | Main → sprint bytes/tick |
|---|---|---|---|---|
| 1k | 0.562 / 0.903 / 2.236 | 0.646 / 1.009 / 1.923 | 686 → 703 | 68,099 → 64,870 |
| 3k | 1.862 / 2.263 / 3.096 | 2.094 / 2.374 / 3.366 | 1,644 → 1,624 | 196,236 → 187,138 |
| 5k | 3.224 / 3.606 / 4.453 | 3.585 / 3.954 / 4.649 | 2,176 → 2,104 | 318,248 → 302,786 |

The simulation costs more time across these medians. The 5k journey count fell about 3.3%. In the separate car-only versus mixed 30 s sample, movement counts were 1,254 → 1,255, 3,016 → 3,050 and 3,950 → 4,079. The figures measure different things and should not be combined.

## Reproduction

Run the Unity suites with the project version in `ProjectSettings/ProjectVersion.txt`. The Windows player audit switches include `-commute-incident-audit`, `-commute-parking-audit`, `-commute-lot-check` and `-commute-rail-check -commute-street-audit`. Launch each independently and check the log summaries. The opt-in street audit walks the actual signal renderer materials through a complete cycle.

```powershell
dotnet build Tools/TrafficBench -c Release
$dll = 'Tools/TrafficBench/bin/Release/net8.0/TrafficBench.dll'
foreach ($flag in '--layout-audit','--movements','--intersection-review','--signal-checks','--corridor-checks','--fleet-checks','--world-checks','--rail-service-checks','--rail-power-checks') {
    dotnet $dll --sprint-2 $flag
}
dotnet $dll --sprint-2 --director-review --matrix --seconds 120
dotnet $dll --sprint-2 --director-review --solos --probe-choice 1 --seconds 240 --outcomes
dotnet $dll --sprint-2 --director-review --parity --seconds 60
dotnet $dll --sprint-2 --director-review --replay --traffic-seed 197 --probe-choice 1 --density 3000 --seconds 400 --outcomes
dotnet $dll --sprint-2 --infrastructure --traffic-seed 311 --pressure --density 5000 --seconds 7200
```
