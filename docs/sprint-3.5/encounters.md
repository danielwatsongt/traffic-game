# Director encounter QA for #81

[Current Windows player, short QA list and matched results](roadblock.md)

The following study used `Builds/Sprint35-DirectorQA/BeThereInFive.exe`. [Per-seed data](encounters.csv) and [previous human QA](human-qa.md) cover the reference builds. Keep #81 open. The probes show better preparation and some improved delivery. No new human delay measurement has been made.

## Clean human runs

Choose the route, traffic seed, population, Director intensity and overrides on the opening screen. The status line tracks world generation. Changing density or seed reloads traffic. The disabled Start turns green when the selected world and traffic are ready. Traffic, clock and physics stay held until Start. Per-power percentages and Solo are under Power probabilities. Reset rules clears overrides. Restart returns to setup using the earlier setup choices. In-run F9 commands do not silently become the next run's initial settings.

For the first comparison, leave every override off. Select 3,000 and pair intensity zero with 100 using seed 197 on the same route. Compare Arterial and Freeway separately and repeat on other seeds. Keep shortcuts, passing and any failed attempts. Export F9 before restarting. Prioritize elapsed time between common checkpoints, changes in driving decisions, safe bypasses and how a slowdown resolves. Record a collision as context only. Treat a drive at 5,000 as a saturation check. Backroads and difficulty balancing remain separate work.

### How the intervention is chosen

* The commute sensor retains a short, plausible approach during a match gap. A moving player must be on the right deck, near the expected path, facing along it and making plausible progress. Retention stops after five seconds with a consistent body, or three seconds without physical samples. A retained approach cannot authorize a signal change. Actual road matching and physical wrong-way detection remain distinct. Recent approach speed carries across surface links and through movements.
* Staged officers reprice travel and stopping runway. A patrol that recently missed has a retry delay. Character assignments test actual closing progress, feasible feeder arrival and approach continuity. Demand considers the fastest arrival bound and avoids piling trips onto an already loaded formation.
* The local survey uses the lane occupancy index. It checks up to 32 nearby entries per parallel lane in a 120 m upstream and 15 m downstream window. It estimates usable alternatives from the shortest queue, clear lanes, spacing, shoulder conditions, access past the inside queue and opposing traffic. This ranks options. It does not create a barrier or authorize movement.
* The Director checks signal deadlines independently of general movement events. It ranks the remaining usable green and the likely discharge on the least queued lane. A currently viable signal, a short launch hesitation or demand aimed at the same directed junction can share an objective ID and get a preference in arbitration. Each still needs its own points, group, slot, probability and safety clearance. A deadline check alone cannot reroll the other powers.
* A constrained queue can create a hesitation opportunity near discharge. It uses an actual stopped car and requires room to leave. A brief delayed launch is released when blocked or no longer safe. It does not move an NPC sideways, change the stop line or slow a committed turn. Existing signals, braking and escape paths remain in force.
* The budget, regeneration, three regular slots, two preparatory slots, default cooldown and relief policies remain unchanged. These rules depend on network topology and live traffic. No game rule tests a particular city, road number, seed or venue.

## Matched evidence

One pass over each of the earlier seed 197 control paths at intensity 100 in simulated traffic seeded 197, 311 and 509. Both densities use the same observed paths and 275 warmup ticks, including the recorded transition from Arterial to Freeway preference. The 5k warmup is intentionally the same for timing and can start below target. The player is an observer. Samples are one second apart with interpolation, no collision body and no camera-based entry while unmatched. The observer cannot take a different path, respond to a queue or accrue delay. These runs measure whether the power reaches a fixed approach. They do not reproduce a human drive or justify a claim of additional commute time.

| Path | Target | Build | Both prep slots full | All regular slots full | Signal starts / reserved | Exposed signals | Feeders arrived / admitted | Road exposures / starts |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| Freeway | 3k | WrongWay | 53.9% | 1.1% | 2 / 18 | 0 | 4 / 47 | 32 / 52 |
| Freeway | 3k | DirectorQA | 12.0% | 5.2% | 5 / 6 | 0 | 22 / 48 | 33 / 85 |
| Arterial | 3k | WrongWay | 24.3% | 11.7% | 7 / 23 | 3 | 19 / 58 | 34 / 53 |
| Arterial | 3k | DirectorQA | 4.6% | 23.5% | 9 / 12 | 5 | 23 / 41 | 36 / 57 |
| Freeway | 5k | WrongWay | 42.1% | 3.6% | 2 / 18 | 0 | 8 / 43 | 36 / 63 |
| Freeway | 5k | DirectorQA | 5.2% | 5.2% | 5 / 6 | 0 | 16 / 28 | 32 / 77 |
| Arterial | 5k | WrongWay | 16.2% | 27.6% | 6 / 25 | 3 | 7 / 51 | 30 / 44 |
| Arterial | 5k | DirectorQA | 1.1% | 32.1% | 9 / 11 | 6 | 25 / 46 | 35 / 52 |

At 3k the number of failed signal reservations dropped from 32 to 4. The new policy makes fewer speculative reservations, and some previously lost approaches are retained. No signal exposure reached the Freeway observer. Total road encounters rose from 66 to 69 at 3k and 66 to 67 at 5k. Many additional starts still missed. At 5k Freeway exposure counts fell. More arrivals alone did not make demand effective. On Freeway the new demand trials still had zero exposure. On Arterial at 3k demand exposure fell from four starts to two. Two shared objectives were logged on Arterial at 3k and four at 5k. No queue launch was delivered on the fixed control paths.

In the 3k isolated patrol test, all three seeds reached the observer on both versions. The revision used five reservations and 349.80 s of combined preparation, down from nine and 691.65 s. At 3k under ordinary competition just one of six revised reservations reached the Freeway observer, compared with one of eight before. At 5k there was no patrol encounter. Named driver delivery was one across the six standard 3k runs on both versions. Separate staging fixtures verified Chad, Derek and a hidden officer with no initial patrol. A 32 m/s scripted observer that yields to a break took 108.40 s versus 95.35 s without one. This cannot tell us whether the owner would escape.

### Controlled queue comparison

Ten physical NPCs, same signal and driver order, with a one-second launch reaction versus normal release. At 1.10 s headway the final car entered in 20.00 vs 18.95 s. At 1.50 s headway it missed the cycle and entered in 49.25 vs 22.00 s. This shows a real movement difference in a marginal queue. It does not establish how often the Director can create one in a human commute.

### Separate policy tests at 3k

Each cell pools the same three seeds, with number of road powers reaching the observer followed by starts. Only one switch changes in each row.

| Rule | Freeway | Arterial |
|---|---:|---:|
| Standard | 33 / 85 | 36 / 57 |
| Shorter cooldown after a missed signal | 33 / 85 | 34 / 56 |
| Allow a deadline before post-start relief ends | 33 / 85 | 36 / 57 |
| Ignore all Director cooldowns | 33 / 84 | 41 / 60 |
| Ignore relief | 25 / 68 | 37 / 54 |

The narrower cooldown did not improve contact. The narrow relief exception made no observed difference on these paths. The broad overrides were mixed. They do not justify replacing the standard policy. Only the narrow experimental flags are bench-only. Ignore relief in F9 also relaxes recent-target and late-forecast rules.

### Reproduction

Run from the Sprint 3.5 worktree using the local DensityQA exports.

```powershell
$logs = "$HOME/AppData/LocalLow/Traffic Game/Be There in Five"
dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --director-review --traffic-seed 197 --density 3000 --one-lap --forward-view --diagnostics --trace --outcomes --f9-observer "$logs/Director-197-7721-15.txt"
```

Use `Director-197-6445-3.txt` for Arterial. Substitute 311 or 509 for traffic seed and 5000 for heavy. For isolated tests add exactly one of `--miss-cooldown`, `--deadline-retry`, `--ignore-cooldown` or `--ignore-relief`. The separate patrol test uses `--solo police`. Baseline and revised references are the preserved local TrafficBench snapshots under Logs/RampFinal and Logs/Delivery81. Revised standard repeats matched all three hashes in every pair. The repeated observations are not additional seeds. The CSV contains 12 baseline, 12 revised standard and 24 policy variant observations. Each passed the movement, population, reservation and drain checks.

## Reading new F9 logs

The original event list, DENSITY, DECISIONS, REJECT, GPS and POSE remain. All new times except explicit seconds are 20 Hz commute ticks. Missing timestamps use -1.

* START reports initial policy, balance and route before the first arbitration. The command list contains the tick-zero settings and any later edits.
* ENCOUNTER joins reservation, physical start, near approach, first exposure, pass, bypass, lost green, exit and recovery by reservation ID. Objective groups compatible actions. Crossing the original station in a different lane is distinct from a confirmed pass of the active effect. A missed reservation has no start. The final record can be live at export.
* The reference speed is the peak in the three seconds before reaching the approach. Slow means below half that speed from a reference of at least 5 m/s. Stopped is under 1 m/s. Speed recovery requires one second at or above 80%. The observation can continue for up to 12 s after release. These overlapping windows describe observed inconvenience, and may reflect existing traffic or driver choices.
* CONTACT records player chassis contact with a non-ground collider and distinguishes simulated traffic from other objects. CONTACT_END marks one second back at 80% of prior speed or arrival. RECOVERY records successful manual resets and penalties. OBSERVATIONS reports totals and dropped records. Collision reports never feed power selection.
* ROAD samples the approach at 4 Hz around encounters and contacts. Each L column gives slow vehicles and nearest center distance ahead within 120 m. A distance of -1 means none observed. The survey also reports clear lanes, queue range and likely escapes. SIGNAL_CHECK identifies the opportunity, blocker, cooldown and deadline. Ranked means the proposal survived the draw, not that it won.
* `python Tools/AnalyzeDirector.py <export> --encounters windows.csv` exports one row per reservation with time intervals. Do not add the overlapping windows together as seconds of delay. Use the matched controls and actual parking times for that comparison.
