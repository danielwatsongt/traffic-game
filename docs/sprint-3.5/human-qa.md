# Human Director QA and recommended changes for #81

## What reached the driver

Five DensityQA exports, seed 197, 3,000 NPCs, 275 warmup ticks, no dropped records or pose samples. The files remain local. Each clock stops at the first parked tick. The dates refer to December 16, 2026. The numbers are individual results, with one drive per condition. Negative change means earlier parking.

| Route and setting | Director-197 file suffix | Parked | Change from route control | Stopped under 1 m/s | Road starts reaching the driver | Road exposure |
|---|---|---:|---:|---:|---:|---:|
| Freeway 0 | 7721-15 | 379.70 s | - | 16.45 s | 0 / 0 | 0 |
| Freeway 100 | 7872-320 | 384.15 s | +4.45 s | 25.20 s | 7 / 21 | 31.00 s |
| Arterial 0 | 6445-3 | 316.40 s | - | 9.30 s | 0 / 0 | 0 |
| Arterial 100 | 6378-303 | 312.70 s | -3.70 s | 6.00 s | 9 / 19 | 39.25 s |
| Arterial 100 with three overrides | 6772-348 | 332.05 s | +15.65 s | 19.10 s | 12 / 24 | 42.30 s |

Road powers here include vehicle behavior, incidents, characters, demand and signals. The exposure counter records proximity and may overlap effects. All runs began at 50. The two Freeway settings were applied at 13.40 and 5.50 s. The first Freeway run already had a GPS effect and a demand reservation. Arterial settings were applied at 3.40, 3.10 and 4.70 s. The last run also disabled relief at 5.50 s, ignored cooldowns at 6.05 s and made points unlimited at 7.30 s. This was a combined policy test. The five runs predate both the freeway GPS repair and Wrong Way Traffic.

### Arterial shows what to target

The standard and unrestricted runs first reached road 23 at 202 and 201 s and road 24 at 232 and 234 s. They reached road 79 at 263 and 282 s. Almost the entire 19.35 s finish difference between these two enabled runs had appeared by road 79. Approximate times come from one-second poses. The control took about 24 s between roads 24 and 79, standard 31 s and unrestricted 48 s. The control was already 12 s behind standard when it reached road 24. Looking only at parking obscures this.

* Standard selected a lane 72 stall at 232.05 s. The driver used lane 73, and the stall logged a bypass, 1.95 s of exposure and zero speed deficit. At 246.95 s the driver reached lane 74 with an empty queue. At 256.55 s they were moving at 11.46 m/s near station 599.
* Unrestricted selected junction 13, lost the approach at 225.80 s, then tried again at 231.25 s. That second attempt caught the 233.20 s phase boundary. At 250.00 s lane 72 reported a queue of 11. At 256 s the car was still moving at 21.21 m/s. By 257 s it was down to 0.21 m/s with four slow vehicles ahead in lane 73. At 276 s it had advanced only about five metres from the 257 s sample.
* The owner confirmed a collision while attempting to thread a gap. The line in the left lane cut off access to the opposing lanes. Cars in the middle and right restricted the remaining choices. The signal logged four seconds of lost green starting at 256.65 s. The collision, existing traffic and time to get free contributed to the stop. The log cannot apportion those seconds. The queue count dropping to zero in the matched lane did not mean a clear escape. The filtering bike recorded no exposure.
* In both enabled drives junction 169 expired at 212.25 s after zero player exposure. At the standard 17 s signal cooldown the next signal could not be reserved until 229.25 s. Only 3.95 s remained to the junction 13 boundary. The next logged standard assessment after cooldown was 232.05 s and selected the stall. Its two-second quiet period crossed the boundary. The aggregate log cannot say whether junction 13 would have won that assessment. The unrestricted run illustrates how valuable a second attempt can be.

### Different failure modes

| Observed run | Both preparation slots full | Three regular slots full | Budget blocks | Cooldown blocks | Post-start relief blocks | Concurrency blocks |
|---|---:|---:|---:|---:|---:|---:|
| Freeway 100 | 53.7% | 1.1% | 0 | 61 | 126 | 0 |
| Arterial 100 | 8.8% | 21.5% | 0 | 77 | 220 | 217 |
| Arterial overrides | 38.5% | 25.0% | 0 | 0 | 0 | 398 |

These are first blockers per power check. They include repeated checks and blocked proposals that might not have succeeded. No enabled drive hit forecast relief. Standard Arterial already had enough points. Removing the rules raised road starts by five and summed exposure by only 3.05 s. The observed difference is concentrated at one junction.

Freeway progress matched at roads 186 and 188 at 279 and 298 s. At 100, three patrol reservations took 229 s and never started. One officer was passed, a long approach expired and that same rider was tried again with insufficient runway. Chad spent 93.15 s preparing on Freeway and 86.2 s on standard Arterial with no start. Across all three enabled runs, 12 of 23 signal reservations failed on road-match loss. In each Arterial run with the Director active, the first three demand targets J45, J23 and J42 produced zero arrivals. Together these six attempts admitted 42 trips. J32 later recorded arrivals and queue growth in both runs, but they reached road 24 within two seconds of one another. The unrestricted light rail warning began at 309.55 s after the last road 80 sample at 306 s. The hold reported no exposure.

## Priority changes to test

1. **Rank the fastest available path through a queue.** At a signal, evaluate each reachable lane, the gaps across them, the shoulder and any practical route to the opposing side. Include the player's current lateral motion, speed and closing distance. Reassess on queue growth, discharge and a new gap. A long queue beside an empty through lane is a poor target. Favor junctions where several lanes are already occupied and a normal phase change would make the driver brake or take a longer way around. Leave a safe stopping distance and a legal way through. Never require a collision.
2. **Keep time for the correct junction.** Plan backward from the latest legal signal boundary. Retry an approach after a brief lane-match gap when position and heading still agree. Require confirmation before applying timing. Avoid letting a low-value stall consume the last opportunity to reserve a signal. Keep the physical phase in force until it drains. Consider a shorter per-target cooldown for a completed shift with no encounter, preserving protections at the same junction. Compare this change alone with the existing policy before removing other safeguards.
3. **Replace unreachable assignments.** Refresh player arrival from real approach speeds, including the roughly 29 m/s surface runs. Compute independent officer, character, train and feeder arrival times including turns and waiting traffic. Cancel a preparation when the earliest plausible encounter falls behind the driver. Avoid immediately selecting the same missed rider. Prefer a nearby hidden feeder or an existing driver. Preserve the last reliable road for prediction across brief gaps, with separate physical checks for opposing travel. A GPS correction alone cannot recover an unmatched physical lane.
4. **Spend existing traffic before adding trips.** Consider existing queue discharge and a reachable green first. Direct only drivers whose movement reaches the intended lane in time. Stop admitting when that lane cannot drain. Reduce priority for unproductive GPS changes and long approaches. Keep the current points and global caps while testing these changes separately.
5. **Evaluate delivery across the whole approach.** Log a short history of per-lane gaps, queue heads, signal state, route confidence and contacts around an encounter. Track entry-to-exit time, speed recovery, bypass and next checkpoint in addition to parking. Compare controls on multiple 3k seeds with an aggressive driver. Check 5k for saturation and gridlock. Run targeted cooldown-only and relief-only comparisons. Do not score a crash as a goal. Backroads is unmeasured. #81 remains open.

## Wrong Way Traffic handoff

`Builds/Sprint35-WrongWay/BeThereInFive.exe` includes the GPS changes and the new Director power. Normal play and F9 use the same physical player observation, independent of a GPS match. The power looks for legal connected approaches, including the street feeding an on-ramp, plus straight continuations across short links. It favors rerouting ordinary drivers, then hidden feeders, then hidden upstream positions on the same road. Visibility, population, braking room, conflicting traffic and travel time can rule out a placement. Existing demand can satisfy the whole limit. New cars must move and turn under the traffic rules. No actor disappears on cancellation. A start records dispatch. Encounter credit requires the actual approach.

A wrong-way driver can also meet natural traffic with intensity zero. Cautious drivers start yielding earlier and distracted or indecisive drivers may brake late. Cars can steer aside while rolling, with extra space on an outside ramp shoulder. Restricted space limits movement. F9 records the source lanes and estimated leads, the number present and encounter outcomes. The ONCOMING summary includes natural reactions and pull-overs.

Reproduce the D4 probe with `dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --wrong-way-check --density 3000 --traffic-seed 197`. Repeat with `--disabled`, seeds 311 and 509, and 5,000 NPCs. After warmup, traffic runs 320 s with the observation center at the ramp. The Director starts at the turn with its initial budget and no competing effects. A fixed obstacle follows a short sideways turn, then accelerates against traffic up to 26 m/s. Only points behind the driver qualify as hidden. It cannot steer around traffic or experience collision delay. Counts are distinct cars within five metres longitudinally in the same lane, including natural traffic.

| NPCs | Seed | Cars on ramp at entry | Cars met at 0 / 100 | Director encounter at 100 |
|---:|---:|---:|---:|---|
| 3,000 | 197 | 0 | 1 / 3 | Yes |
| 3,000 | 311 | 0 | 1 / 3 | Yes |
| 3,000 | 509 | 0 | 0 / 2 | Yes |
| 5,000 | 197 | 3 | 5 / 5 | No dispatch |
| 5,000 | 311 | 3 | 5 / 5 | No dispatch |
| 5,000 | 509 | 5 | 6 / 6 | No dispatch |

All 12 runs respected the population target. All 123 EditMode tests passed. A focused Unity PlayMode check of the D4 camera passed. Looking straight up the ramp from near the merge, none of the sampled feeder positions qualified as fully hidden by ground or deck alone. A separate controlled test verified an occluded feeder car turned onto a visible street. The full PlayMode suite and a human wrong-way drive on this build remain unverified.

## Clean-start follow-up on December 16

The two later human drives used world and traffic seed 197, 3,000 NPCs, 275 warmup ticks, intensity 100 from tick one, no overrides and no dropped samples. Both predate The Rolling Roadblock. Counts in this follow-up exclude GPS and final parking and include rail and animal crossings. Times come from the first parked tick at 20 Hz. The differences use the earlier intensity-zero drives above, which used an older build and changed settings after departure. These are historical comparisons. Neither measures causal delay.

| Route | Director-197 file suffix | Parked | Change from historical control | Stopped under 1 m/s | Physical encounters exposed / started | Summed physical exposure |
|---|---|---:|---:|---:|---:|---:|
| Freeway | 7630-421 | 375.30 s | -4.40 s | 7.40 s | 10 / 26 | 35.05 s |
| Arterial | 6816-405 | 336.30 s | +19.90 s | 11.25 s | 14 / 26 | 45.60 s |

* Freeway had nine lane-pace starts. Four recorded exposure. During the two starting at 192.55 and 246.75 seconds the minimum observed speeds were 28.93 and 29.32 m/s. The stall was bypassed. The rolling restriction at 157.05 seconds overlapped four contacts. The car slowed from 25.70 m/s at 160 seconds to 20.88 at 163 seconds, then registered a contact at 163.45. Demand and signals had zero exposure.
* The Director reserved a motorcycle at 154.25 seconds. Patrol #3958 started on lane 477, a stretch the player had already cleared, with a 51.5-second approach estimate for road 176. At 188.90 the player was on exit-only lane 486. At 191.75 the reservation failed with route lost, with the officer still on lane 478. The player returned to through lane 485 at 192.55 and reached road 176 by 195. Even perfect route continuity could not put that bike ahead. The 111 police checks included 53 vehicle-group rejections, 35 busy or fleet cooldown, 14 without a hidden approach, six for relief, two for capacity and this single dispatch.
* Arterial had one successful demand delivery out of seven reservations. At junction 32, two dispatched trips arrived. The local queue reached 20. At 230 seconds lane 66 had 12 queued, 67 had one and 68 had none. The driver approached in lane 68 at 28.69 m/s under red, slowed to 22.86 m/s at 233 seconds and registered contacts at 233.40, 233.70 and 233.85. The minimum speed was near zero at 235. The 12.70 seconds of demand exposure overlap a pace intervention and the collision sequence. There is no basis for assigning the queue, stop or recovery time entirely to the Director. All three exposed rolling restrictions logged bypasses. One of three activated signals recorded exposure.
* The owner reported frequent crashes. Neither the contact count nor overlapping exposure represents additional commute time. Compare speed and lane choices before first contact and keep subsequent recovery separate. The two drives support continuing the work under #81.
