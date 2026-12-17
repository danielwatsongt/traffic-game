# Director density study for #81

The gameplay baseline is 3,000 NPCs. Heavy traffic is 5,000. The 1,000-NPC fixture is a diagnostic control only. Do not use the 300 and 1,000 results in the earlier handoff as acceptance evidence. This investigation leaves gameplay, availability rules and the driving controller unchanged.

## Findings

The owner reached the same late Freeway checkpoint at 298 s in both drives. The finish differed by 4.45 s. The Director failed to deliver a sustained road delay in this pair. On the owner's enabled drive, both staging slots were busy 53.7% of the time and all three ordinary slots just 1.1%. Three police reservations took a combined 229 s without a break. The strongest next candidates are short intercepts using existing traffic, releasing missed approaches quickly and keeping a viable plan through a brief road-match loss.

At 5k, controlled probes produced more exposures than at 3k. In physical drives, pre-existing queues absorbed early differences and a late arrival forecast shut down many new attempts. Neither more starts nor higher cumulative exposure demonstrates extra travel time. Keep #81 open.

## Physical Windows results

[Per-drive results and local log names](density-drives.csv) cover three matched traffic seeds plus a separate repeat. Times are simulated seconds through parking. Change is intensity 100 minus off. A failed drive has no finish time. The 875 s column shows route distance at the last scheduled sample before the 900 s deadline, in meters, off then 100.

| NPCs | Seed | Off | Intensity 100 | Change | Distance at 875 s |
|---:|---|---:|---:|---:|---:|
| 3,000 | 197 | 1,606.1 | 1,482.6 | -123.5 | 6,138 / 6,375 |
| 3,000 | 311 | 1,375.8 | Stuck at 717.3 | Unknown | 6,620 / ended |
| 3,000 | 509 | 1,784.2 | 1,562.0 | -222.2 | 6,273 / 6,254 |
| 3,000 | 197 repeat | 1,690.8 | 1,646.2 | -44.6 | 6,154 / 6,380 |
| 5,000 | 197 | Time limit | Time limit | Unknown | 2,432 / 2,782 |
| 5,000 | 311 | Time limit | Stuck at 1,736.4 | Unknown | 5,770 / 2,773 |
| 5,000 | 509 | Time limit | Time limit | Unknown | 2,662 / 2,726 |

All parked drives were late. The 3k seed 311 enabled car lost progress near a displaced vehicle and guardrail around 2,778 m. At 5k five drives hit the 1,800 s limit and one lost progress. At 1,680 s all three enabled 5k cars were behind by 52, 472 and 28 m respectively. These are incomplete outcomes. There is no comparable 5k parking delay and averaging only successful finishes would hide the failures.

### Where the negative results developed

* Seed 197 at 3k was 1,291 m behind at 490 s with the Director on. By 735 s both cars were at about 6,080 m on the D4 approach. By 980 s the enabled car led by 428 m. It first sampled beyond 6,000 m 70 s later and beyond 6,500 m 140 s earlier. The lead was already 142.14 s at the lot entrance. Parking reduced it.
* Seed 509 at 3k was 1,078 m behind at 735 s and 6 m ahead at 980 s. It first sampled beyond 6,500 m 105 s earlier and reached the lot 223.61 s earlier. Samples are approximately 35 s apart.
* The seed 197 repeat used DensityQA. It reproduced the exact 490 s gap but a smaller finish difference. Identical starting seeds do not guarantee identical Windows physics histories. The primary seed 197 pair had five incidents off and three at 100, the repeat six and three. These traces locate the reversal in queue progression. They cannot isolate a particular power, recovery, gap or signal cycle as its cause.

Across the three primary 3k enabled drives, 47 of 133 recorded road outcomes had exposure, totaling 355.9 s. Only one of 13 police reservations activated. At 5k, 50 of 81 outcomes had exposure totaling 482.7 s, and none of 10 patrols activated. At 5k, 277.7 s of exposure came from outcomes with zero recorded speed deficit. No corridor demand exposure was recorded in 14 starts at 3k or 12 at 5k. Durations and completion status differ across these drives. Use the fixed-approach comparisons below to compare opportunity rates.

## Collecting human drives

Launch `Builds/Sprint35-DensityQA/BeThereInFive.exe`. Start with Freeway, traffic seed 197, 3,000 NPCs. Repeat with Arterial and Backroads. Use the same world, starting point and parking settings within a pair. Use your usual driving style including legal passes. Set the Director off for one run and at 100 for the other before driving away. Leave Solo, Trigger Now and the budget, cooldown and relief overrides alone for the pair. A separate manual power test is useful if labeled. A recovery, route change, failed run or late finish is still useful data.

After parking or stopping a failed run, choose F9 and Export log before restarting. The file goes to `%USERPROFILE%/AppData/LocalLow/Traffic Game/Be There in Five/Director-*.txt`. Export even when disabled. Note any deliberate waits, shortcuts and which interventions actually changed a decision. The preference in the log describes selected guidance, which may differ from the route driven.

### Reading the log

The original replay definitions, commands and bounded event list come first. Search the file for these trailing records.

| Record | Meaning |
|---|---|
| DENSITY | Counts in simulation ticks, 20 per second. Includes stopped below 1 m/s, unmatched road, time near at least two slow vehicles on the same lane within 120 m and time another moving car was farther ahead. Occupied and preparing histograms start at zero slots. First arrival tick is -1 until parking. |
| DECISIONS | One row per power checked. Checks include scheduler gates. Evaluated means the Director called the power. Proposed means it returned a candidate. Ranked means it survived all checks and the probability draw. Ranked minus reserved gives losses to other proposals. Manual checks are included and counted separately. Pending, blocked and live durations are per-power ticks. |
| REJECT | First blocking reason for each unsuccessful check. A group already in use prevents evaluating that power, so rejection counts cannot be read as independent causes. Each power stores up to 32 distinct reasons plus Other. |
| POSE | First tick, one-second samples and arrival. Includes preference, road, lane, station, speed, nearby slow count, population, remaining time, intensity and slot occupancy. Up to 3,600 samples, separate from the replay ring. Off and intensity zero both show 0. Commands disambiguate them. First arrival freezes sampling. |

The time remaining reflects gameplay penalties. Pose cadence follows simulation time. For a finished human run, use the deadline minus remaining time at arrival as the game clock. An export without an arrival sample is incomplete for a time-to-finish comparison. The earlier trace lacked these samples. It covered only occasional opportunities and enabled periods, and police Solo after 273.25 s changed the policy. It cannot supply an off control.

## Methods

1. **Physical Windows drives.** A fixed-route steering controller drives a real simulated car. It aims for 90% of the current path speed, capped at 25 m/s, brakes for turns and traffic, and can reverse to recover. It does not choose an opportunistic shoulder pass or a faster adjacent queue. Ignoring lights does not let it drive through other cars. The same route, traffic seed, population and driving policy are paired off versus intensity 100. Interventions can change vehicle identities, downstream queues, parking, collisions and recovery. These divergent histories are part of a paired outcome, not proof of what any single event caused.
2. **Traffic-only probes.** Matched poses at each density isolate how the Director responds to an approach. The observer is not a car, does not wait behind a queue and cannot experience travel delay. The default probe omits connector time, even though the Director includes it in its forecast. A second variant traverses each connector and uses the gameplay GPS matcher. The camera approximation admits only positions more than 30 m behind the observer or outside the usual visibility envelope, subject to the existing exclusion checks. A faster variant uses 118% of freeway design speed instead of 82%, keeping surface speed at 82%. It approximates speed sensitivity only.
3. **Queue tests.** Observe when two closely spaced stopped vehicles begin separating, and compare a small controlled intervention on actual signal queues. These tests never alter the shipped controller.

Exposure measures seconds a power reports the driver within reach of a live effect. It can overlap across groups and include a stationary player. It cannot measure incremental delay. We count proposals and exposure separately from elapsed time. The human report of under eight minutes and the original 1,606.1-second off run are different driving policies. The script took more than 3.3 times as long, despite ignoring lights.

## Human evidence and delivery

The new DensityQA export `Director-197-7721-15.txt` recorded seed 197, 3,000 NPCs and a first parked tick of 7,594 (379.7 s, about 6 min 20 s). It switched to intensity zero at 13.40 s after one demand admission and a brief false ETA. This is a near-off reference. The paired run is below.

The 1,606.1 s Windows off result took 4.23 times as long. In the human trace, the median one-second speed on matched roads 169 through 187 was 28.56 m/s. The driver reached road 182 at approximately 243 s, crossed road 186 at about 28 to 29 m/s, switched from lane 518 to 516 and continued onto road 188. The script instead followed the planned D4 exit and spent minutes crawling. The trace had only 3.65 s with at least two slow vehicles ahead on the matched lane. No-match periods cannot contribute to this count. It spent 16.45 s below 1 m/s and 73.15 s without a Director road match, including parking. Fifty-eight unmatched one-second samples were above 10 m/s. Neither the export nor a lane number proves why a road match was lost.

### Owner's Freeway pair

Both exports use seed 197, a 275-tick warmup, 3,000 NPCs and Freeway guidance after initial setup. Both begin at intensity 50. The first set intensity to zero at 13.40 s and the second to 100 at 5.50 s. Neither lost pose samples. Treat these as the owner's off and 100 drives with a short common default setting, not a controlled switch at tick zero.

| Measure | Director-197-7721-15 | Director-197-7872-320 |
|---|---:|---:|
| First sample on road 169 | 77 s | 72 s |
| First sample on road 182 | 243 s | 242 s |
| First sample on road 186 | 279 s | 279 s |
| First sample on road 188 | 298 s | 298 s |
| Parked | 379.70 s | 384.15 s |
| Below 1 m/s | 16.45 s | 25.20 s |
| No road match | 73.15 s | 73.20 s |
| Two slow cars ahead on matched lane | 3.65 s | 11.00 s |

The observed difference was +4.45 s (1.17%). One pair cannot attribute the difference to any power. The second run recorded parking pressure from 363.70 s and parking exposure from 367.85 s. Road progress was very similar before the final approach. The on run had 946 evaluated road checks, 134 proposals, 32 reservations, 21 starts and seven exposed outcomes totaling 31.00 s. GPS exposure totaled 30.30 s separately. Both staging slots were occupied for 206.30 s, all ordinary slots for 4.20 s. There was just one assessment tick during 220 ticks near two slow vehicles.

* The player passed patrol 3169. The next dispatch to road 182 expected 90.7 s of travel and failed after 125 s. The Director immediately tried the same motorcycle again. It failed for insufficient runway. In all, 83.45 of 229 preparation seconds coincided with blocked activation. An activation block during travel does not prove the rider was ready.
* Four of six signal reservations lost the road match, one lost the directed approach and the only activation recorded zero exposure. The rolling restriction exposed the driver for 1.70 s. Chad prepared for 93.15 s without starting. Linda recorded 6.50 s of exposure.
* Demand at J164 and J18 lost the corridor with one and six admissions respectively and zero arrivals. J83 admitted one trip and it arrived. No queue growth or exposure followed.

### Reusing the recorded approach

Using only the first, near-off drive, the `--f9-observer` bench reads one-second pose samples, interpolates speed, time remaining and same-lane position, switches lanes at the midpoint and preserves unmatched samples. During an unmatched interval it retains the last visibility location and removes camera-based placement. No player body steers, blocks other cars, reacts to hazards or chooses a new route. All three traffic seeds use the file's 275-tick warmup and intensity 100 throughout. This tests availability on the observed approach. It cannot estimate the human's arrival time with interventions. The original file stays local.

| NPCs | Road checks evaluated | Proposals | Road starts | Exposed | Staged starts / reserved | Three regular slots full | Two staging slots full |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 3,000 | 2,251 | 448 | 52 | 32 | 3 / 25 | 0.58% | 53.91% |
| 5,000 | 2,301 | 434 | 63 | 36 | 4 / 22 | 2.39% | 42.13% |

At 3k, 20 dispatches failed and two were still pending at the observation cutoff. One of eight police reservations activated. Three missed the player, two lost the corridor and two expired. Eight of nine failed demand reservations lost the target corridor. At 5k none of six police reservations activated. At each density 16 of 18 signal reservations failed, 12 on road-match loss and four after departing the approach. The signal logic abandons after 40 unmatched ticks. One-second sampling makes the precise boundary approximate.

Prioritize reacquiring the same directed approach from a short, geometrically consistent gap. Continue observing an existing preparation while uncertain, with a bounded deadline and a fresh safety check. Do not latch a signal, move an actor onto a different road, or infer an off-road driver's intent solely from stale GPS. A real change of departure should cancel the target. For this driver, speculative trips to a distant ramp are competing for both preparation slots while immediate physical capacity is often idle.

## The late-forecast gate

The Windows 5k intensity-100 trials made their last observed starts at 531.35, 498.00 and 475.75 s (seeds 197, 311 and 509). Long periods of crawling followed. Normal scheduling blocks new starts when estimated travel exceeds remaining time by over 90 s, even if traffic has supplied targets. In a 900 s trip this rule necessarily applies after 990 s whenever a finite nonnegative ETA is available. A preparation that already exists can still commit. Parking and other periods without an ETA can behave differently.

Test this independently by holding the observer at 300 m on lane 6 for 500 s during a 750 s probe. At 3k, 2,961 of 13,050 individual power checks hit the forecast gate first (22.7%). At 5k, 5,372 of 13,260 did (40.5%). Across the three 5k seeds there were no new starts from 600 to 750 s. With the existing relief override there were 43. That override also suppresses recent-target protection and post-start relief. The intervention history changes, so this is not an isolated causal estimate. No relief rule was changed. The original human export `Director-197-10309-392.txt` had zero observations beyond this gate before police Solo. The script and the human are testing different policy states.

## Observed opportunities

The primary fixed-path comparison traverses the Freeway route including connectors and uses the gameplay GPS matcher. Each drive lasts 472.9 seconds. Pool three traffic seeds (197, 311, 509) at intensity 100. A road check is one power assessed on a sensor event, including vehicle, character, signal and demand groups. Exclude GPS, rail, parking and crossings. [Per-power data by seed](density-powers.csv) includes standard (matched) and faster (matchedFast) runs.

| NPCs | Checks | Evaluated | Proposed | Ranked | Reserved | Started | Exposed | Exposure sum |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 3,000 | 6,084 | 3,058 | 463 | 177 | 97 | 80 | 41 | 174.50 s |
| 5,000 | 6,228 | 3,012 | 447 | 197 | 109 | 90 | 53 | 226.95 s |
| 1,000 control | 6,012 | 2,774 | 370 | 123 | 83 | 67 | 25 | 98.45 s |

The proposal rate among powers actually evaluated is 15.1% at 3k and 14.8% at 5k. The mix changes. Cautious gap produced 59 then 75 proposals and pace produced 66 then 72. Named characters fell from 160 to 124. At higher density more powers reached the player. Proximity to an already stationary car can inflate exposure without costing a second.

### Selected first rejection reasons

| Blocker | 3k | 5k | 1k control |
|---|---:|---:|---:|
| Group busy | 2,619 | 2,790 | 2,911 |
| Existing named actor without legal intercept | 569 | 638 | 371 |
| No unobserved connected character approach | 364 | 351 | 306 |
| Moving actor, braking or bypass requirement | 301 | 271 | 319 |
| Cooldown | 272 | 281 | 241 |
| Driver expected to depart first | 198 | 175 | 145 |
| Probability | 195 | 204 | 165 |
| No feasible feeder with room | 110 | 116 | 78 |
| Concurrency cap | 90 | 24 | 3 |
| Preparation cap | 44 | 11 | 25 |

A single busy group can prevent several powers from being evaluated. This includes the current power itself and repeated assessments. The combined incident rejection cannot separate missing vehicles from insufficient clearance.

| NPCs | All three regular slots occupied | Both preparation slots occupied | Dispatch starts / reservations | Patrol preparation blocked from committing |
|---:|---:|---:|---:|---:|
| 3,000 | 7.0% | 33.5% | 10 / 20 | 144.05 of 338.40 s |
| 5,000 | 9.1% | 25.5% | 10 / 19 | 71.25 of 125.05 s |
| 1,000 control | 6.3% | 40.3% | 13 / 25 | 141.45 of 532.40 s |

Regular slots include pending non-dispatch work and release. Dispatch covers police, named actors and demand. Blocked ticks include distant actors still in transit when the cap or group would have prevented starting. They give an upper bound on interference. Raising the global cap alone is unlikely to solve delivery.

* Police started 1 of 3 reservations at 3k and 1 of 2 at 5k. With police Solo and the bench's budget, gameplay relief and Director cooldown overrides, results were 2 of 5 and 0 of 2. At 5k one route was lost and one approach timed out. Seed 509 reported patrol busy or cooling down on 103 of 115 checks and no hidden approach on 12. The independent natural schedule shares a traffic-system cooldown. Suppressing only that schedule under Solo changed results to 2 of 6 and 1 of 7. This opened attempts but left timing misses. Each change can alter subsequent traffic.
* Signal timing started 5 of 12 and 6 of 15 reservations. It reached the player twice and three times. A green can end long before the player gets to the queue head.
* Demand admitted 53 trips with 17 arrivals at 3k and 47 with 22 at 5k. Of 11 starts only one recorded queue growth during the effect. Neither density recorded any demand exposure.
* Named drivers delivered 4 of 8 and 3 of 8 reservations. Filtering produced no proposals at either density. A crowded seam can leave no safe way back into a lane.

### Speed and route sensitivity

Increasing freeway pace from 82% to 118% of design speed while keeping the surface pace at 82% cut the probe lap to 395.85 s. At 3k this gave 413 proposals, 64 starts, 31 exposures and 129.30 summed exposure seconds. At 5k it gave 379, 79, 49 and 190.00. Exposure per minute changed from 7.38 to 6.53 s at 3k and from 9.60 to 9.60 s at 5k. Only one of five staged patrols at 3k and neither of two at 5k started. The probe drives through queues at the prescribed speed. It cannot reproduce human decisions or impacts.

The earlier 371 s lane-only fixture suggested the opposite exposure trend, 146.25 to 120.15 seconds as density rose. It reported three successful police Solo starts from three reservations at 3k and zero from four at 5k, all four late. This fixture skipped about 101 seconds of transition and used ideal lane identities. The connector and GPS comparison shows why these results should not be generalized.

## Working with queues

At least two vehicles below 2 m/s ahead within 120 m on the same lane occurred during 11.5% of observation time at 3k and 13.4% at 5k. A moving vehicle farther ahead was also present during only 1.49% and 1.10% of total time. More stopped cars need not mean more usable movement.

The queue audit follows unique pairs of neighboring vehicles. Both must first be below 2 m/s, 5 to 25 m apart, with a settled ordinary follower 10 to 120 m ahead. Within five seconds the leader must reach at least 2 m/s and move at least 1 m/s faster than the still-slow follower. This is a screen, not proof that intervention is safe.

| Full connector probe | Slow pairs | Opening | Coincided with an assessment | Vehicle group free sometime | Free with no assessment |
|---|---:|---:|---:|---:|---:|
| 3k | 213 | 12 | 3 | 7 | 5 |
| 5k | 270 | 11 | 5 | 2 | 1 |
| 3k faster | 194 | 14 | 1 | 9 | 9 |
| 5k faster | 271 | 4 | 2 | 4 | 2 |

The earlier lane-only screen found 9 openings at 3k and none coincided with an assessment. The same earlier screen on full Arterial and Backroads laps found 8 and 29 openings respectively. Route lengths and junctions differ. Human comparisons on all three routes will help.

### Controlled queue experiment

The first two minutes of the Freeway-only search yielded no qualifying signal pairs. Broadening the search to all three commute routes yielded lanes 272 and 36. Test three seeds at both gameplay densities. Find a signal about to release two stopped ordinary cars with upstream room and an open receiving lane. Use the baseline green to identify movement, restart identical simulations, match the same IDs and final red tick and modify only the waiting lead car. This deliberately uses hindsight to measure a mechanism. A live power would need a prediction.

Lowering the lead car's desired speed by 22% left the follower's launch and exit ticks unchanged in all six trials. A 1.25 s bounded pause before moving shifted both by 25 ticks or 1.25 s in all six. Every originally stopped vehicle that cleared on the control green still cleared within the same green. In `Traffic.Follow`, the speed preference acts through the fourth power of the speed ratio. Extra headway is multiplied by current speed. Neither changes initial acceleration at rest. A local delay can also disappear in a later queue.

### Next implementation priorities

1. Detect a newly opening gap or imminent queue discharge. Reuse an existing stopped follower. Check downstream space, crossing clearance, upstream storage and braking. Never hold a vehicle already committed to a turn.
2. Estimate how many vehicles can clear the next green or merge relative to the player's position. Prefer a short lawful timing change near that threshold. Skip it when movement is impossible, a clear lane already exists, or the next queue is likely to absorb the effect.
3. Forecast the player and patrol separately. Protect an imminent viable setup from competing preferences and release an unreachable reservation early. Distinguish a distant natural break from a local conflict. Keep population, camera and braking checks.
4. Compare human route checkpoints as well as parking times before tuning cost, chance or caps. Leave #81 open.

## Reproduction and validation

From the project root, use the preserved WestFarm player for the primary pairs. Use the DensityQA player for the seed 197 repeat. The world is unchanged. Replace the seed, density and log name for each trial. Add `-commute-director -commute-intensity 100` for the enabled half. Use the same controller and clock settings in both.

```powershell
$player = (Resolve-Path Builds/Sprint35-WestFarm/BeThereInFive.exe).Path
$drive = "-batchmode -nographics -noaudio -job-worker-count 2 -commute-time 50 -commute-stall 240 -commute-limit 1800 -commute-ignore-lights -commute-traffic-seed 197 -commute-drive 1 -commute-density 3000"
Start-Process -FilePath $player -WorkingDirectory (Split-Path $player) -WindowStyle Hidden -Wait -ArgumentList "$drive -logFile $PWD/Logs/check-197-3000-0.log"
dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --director-review --diagnostics --probe-choice 1 --traffic-seed 197 --density 3000 --one-lap --trace --outcomes --forward-view --queue-audit --connectors --freeway-percent 82
dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --queue-release-check --density 3000 --traffic-seed 197
```

Repeat for seeds 311 and 509 and for 5k. Change the pace to 118 for speed sensitivity. For police isolation add `--solo police` with and without `--no-random-breaks`. For the human approach replace `--connectors --freeway-percent 82` with `--f9-observer "path to export"`. For the forecast test use `--seconds 750 --queue-seconds 500` instead of one lap, with and without `--ignore-relief`. Use `python Tools/AnalyzeDirector.py` followed by the F9 or TrafficBench log paths to summarize comparable runs. Keep the off and enabled reports separate. The tool checks decision and slot totals and accepts `--csv` with an output path.

DensityQA built successfully. 113/113 EditMode tests passed, including recording while disabled and preserving replay commands. For the 3k seed 197 connector probe, switching diagnostics on preserved hashes for traffic (`ace070ca2e0dcdb1`), guidance (`82971aed993eec6d`) and events (`0f5a3aa7ee210486`). Standard and faster connector probes passed. The police Solo probes with zero starts failed their delivery check. The preceding WestFarm player passed 29/29 PlayMode tests. That suite has not been rerun since the telemetry changes.
