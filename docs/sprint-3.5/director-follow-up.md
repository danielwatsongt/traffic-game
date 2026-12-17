# Director follow-up for #81

Use `Builds/Sprint35-WestFarm/BeThereInFive.exe` in the Sprint 3.5 worktree. Earlier handoffs remain available for comparison. The owner rejected the earlier build in free driving. Keep #81 and the merge gate open until the owner reviews this player.

## What the two owner traces establish

* In `Director-197-10309-392.txt`, 9 of 26 starts before the police Solo were ETA or stale-report effects. NPC 2531 settled at 177.10 s and was released at 177.40 s. The old shared clearance message cannot distinguish actor loss, bypass closure, spillback, junction clearance or rail clearance. Each now has its own reason. The two rolling restrictions were bypassed. A real bypass remains valid.
* J23 and J174 admitted no trips. The J18 wave was stopped at 273.25 s, 50.4 s after activation, short of its 68 s feeder estimate. The log proves zero arrivals by cancellation. It cannot establish what would have happened later. Chad and Derek had no recorded encounter. Police Solo at 273.25 s accounts for the subsequent absence of other Director powers. The request at 275.15 s timed out at 305.15 s.
* In `Director-197-7640-82.txt`, all 17 animal requests were between ordinary assessments at 220.45 and 359.00 s. There were also four Clear and Solo and three Solo commands. Traffic ticks continued. The ordinary commute sensor reassesses a stationary matched road after six seconds, but loses that path when a lane is unconfirmed or unavailable. The export lacks intermediate positions, so it cannot identify exactly when the match was lost. The last confirmed position, lane 431 at 381.49 m, is 17.5 m from the gate. A timed approach several seconds ahead was a poor fit for a stopped observer here.

## Changes

The Director favors physical opportunities, spaces automatic GPS reports by at least a minute after a start and backs off after a failed offer. Normal chance, budget, recovery, overlap and physical safety checks still apply. Two pending dispatch slots supplement three live slots. Incoming actors still reserve points. They continue to update while waiting for room to activate. A distant police approach allows shorter vehicle effects before the encounter.

The planner checks existing officers first. Otherwise it searches backwards through legal entries or along a hidden upstream section. It forecasts travel to setup and the braking sweep, adjusts the officer's preferred pace during approach, and checks actual gaps before committing. A cancelled patrol continues as ordinary traffic. Natural breaks cannot take the reservation. The officer covers two through lanes and leaves auxiliary exits open. F9 shows staging, approaching, ready, active and releasing. The same hidden-entry budget and physical traffic rules support ordinary driver preferences, incidents and riders approaching a real queue. Full populations can trade an unobserved ordinary trip for an actor. The presentation checks a padded view and minimum distance. Without camera evidence the fog-distance rule applies.

Incidents prefer close encounters with passing traffic and enough remaining hold. They release after the driver passes or when clearance disappears. Regional demand uses shorter sections of known trips, bounded replacement supply, current storage and a formation margin. Admission, arrival and local queue growth are separate. A character must reach the same stretch and direction within 40 m before charging. An expired preparation refunds its reservation.

Trigger Now checks on the next simulation tick, retries independently of movement and logs the reason for rejection. It skips automatic chance and gameplay relief. Solo alone leaves ordinary scheduling in place. A stopped observer within 150 m can request a nearby real crossing even without GPS. Focus road, farm radius, actor recovery, footprints, braking and pedestrian walk phases still apply. Both pasture and herd cows have dynamic 1,320 kg bodies with upright constraints and limited walking force. The farmer remains on the original path. Cars see cows on pavement even if they lag behind the herd.

## Focused checks

* With no starting police, normal and manual dispatch completed all five phases, with one charge at activation. A separate generated-road test initiated at road 182 and started a break on road 186 after 37.2 s at 18 m/s. These tests use a traffic observer and do not replay human controls.
* At 32 m/s, a yielding observer covered 3,050 m in 95.35 s off and 108.00 s with a staged break. This isolated trial assumes the observer yields. The road 182 and 186 trials took 14.7 s unobstructed, 28.1 s following a rolling restriction and 32.5 s following a stall. The legal lane escape took 14.7 s in both cases.
* Separate tests exercise hidden placement, no free slot, Chad and Derek catching up alongside a moving player footprint, collision response and return of a cow, and a blocked crossing followed by clearance. The WestFarm position test deliberately removes the road match, disables natural events and checks the herd starts without an opportunity edge.
* The graphics test renders WORK / PARKING and CLOVERLEAF TRANSFERS after requesting plate characters on the shared font. Static signs now retain their own atlas and matching glyph coordinates. Local captures are `Logs/work-sign.png` and `Logs/freeway-sign.png`.

## Matched Windows drives

The Freeway script uses seed 197, 600 warmup ticks and identical driving settings for both runs. It ignores lights but follows traffic and a fixed route. The Director can change other vehicles, queue discharge, impacts and parking availability. Times include all such changes. These are simulated seconds, with a 900 s deadline. A timeout is a failed trial and has no arrival time.

| NPCs | Off, lot / parked | 100, lot / parked | Change to lot / parked |
|---:|---:|---:|---:|
| 300 | 595.58 / 620.9 | 673.21 / 696.6 | +77.63 / +75.7 |
| 1,000 | 634.57 / 658.0 | 685.51 / 742.3 | +50.94 / +84.3 |
| 3,000 | 1,587.02 / 1,606.1 | 1,444.88 / 1,482.6 | -142.14 / -123.5 |

The 300-car run included a bypassed rolling restriction, a stall with zero exposure and a late demand wave with queue growth. At 1,000, two stalls had 14.90 and 3.05 s of exposure. Four patrol approaches at that density failed before commitment. GPS accounted for 9 of 40 and 9 of 47 starts at 300 and 1,000. The scripted player ignores false estimates. In both runs a difference was already present at the lot entrance. Neither pair isolates any single cause.

**At 3,000 the full-drive objective remains unproven.** At 490 s the control had covered 5,331 m and the directed car 4,040 m. One restriction and one stall had 10.80 and 15.90 s exposure. The latter saw six additional queued cars. A different restriction missed completely and two stalls were bypassed. Both runs queued near D4. At 735 s the control had covered 6,082 m and the directed car 6,085 m. By 980 s the directed car led by 428 m. The control had five incidents and recoveries versus three in the directed drive. Both missed the 900 s deadline. The directed car reached the lot and parked sooner. The script does not establish which event caused the difference.

GPS took 10 of 61 starts at 3,000. Derek reached 4.85 s of contact. The three patrols on roads 172, 176 and 186 exhausted their setup room before a safe, timed sweep. Six demand windows reported 81 admissions and 26 arrivals in total. One J16 wave saw queue growth of three and 16.15 s of effective hold, but the driver was still upstream. No demand exposure was recorded. In the 1,000 run Chad reached only 0.50 s of contact. More requests reaching actors does not guarantee human inconvenience.

**Owner gate.** Repeat the seed-197 Freeway pair with aggressive human driving. Compare the time to road 182 and the D4 queue separately from time to the lot. Check whether passing a restriction requires a meaningful maneuver. Preserve the option to take a clear lane. Do not accept #81 on the strength of the isolated demonstrations.

### Earlier builds

The earlier Sprint35-QA intensity-100 run at 3,000 reached the lot at 1,634.72 s and parked at 1,660.0 s. In the intermediate Sprint35-Director81 build the 3,000 control parked at 1,706.8 s. Its intensity-100 pair failed the 240 s progress check at 1,158.8 s on lane 517 near a displaced vehicle and two stopped lines. No intervention delay can be assigned to that failure. At 300 and 1,000 that intermediate build parked in 619.5 / 744.4 and 662.1 / 759.9 s off / 100 respectively. The first Sprint35-Staging handoff had no usable headless drives because graphics-free startup lacked a font texture. Use the WestFarm player above.

### Automated validation

All 112 Unity EditMode and 29 PlayMode tests passed for WestFarm. TrafficBench fleet, corridor, world, rail power and signal checks passed. The stationary crossing tests include 17 blocked button presses and a retry after clearing the obstruction. The physics test uses an equal-mass bumper and checks displacement, continuous movement and return. The driver script does not test cattle collisions.

### Traffic-only checks

A fixed legal sequence of Freeway poses at 3,000 vehicles over 375 s, plus 90 s of drain, matched on fresh replay. It recorded 27 starts, 5 GPS, 17 exposed, zero jumps or illegal transitions and no remaining effects or reserved points. Ten feeder admissions produced five arrivals and no additional standing queue during the measured effect. One patrol missed the driver. Intensity zero and disabled matched in a separate 120 s check. These fixed inputs cannot establish seconds lost.

A separate Solo probe uses a conservative rear-only view and no initial patrols. It reserved patrol 3832 at 97.25 s, approached from lane 469 and began the sweep on road 172 at 159.90 s. It released at 174.30 s and completed at 174.35 s. The observer passed in another lane. Chad and Derek each reached one encounter in two reservations, with 3.4 and 0.5 s of exposure. Demand Solo produced six arrivals from 18 admissions and no measured standing queue. The Solo tests ignore budget, cooldown and gameplay relief. They test feasibility under those conditions.

## Reproduction

For the matched drive, run from the Sprint 3.5 worktree and change `$density` to 300, 1000 or 3000. Keep separate logs. The automated runs here use `Logs/farm-drive-<density>-<level>.log`.

```powershell
$density = 3000
$exe = "$PWD/Builds/Sprint35-WestFarm/BeThereInFive.exe"
foreach ($level in 0,100) {
    $options = "-batchmode -nographics -noaudio -job-worker-count 2 -commute-time 50 -commute-stall 240 -commute-limit 1800 -commute-ignore-lights -commute-traffic-seed 197 -commute-drive 1 -commute-density $density"
    if ($level) { $options += " -commute-director -commute-intensity 100" }
    Start-Process -Wait -WindowStyle Hidden -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList "$options -logFile $PWD/Logs/recheck-$density-$level.log"
}
dotnet run -c Release --project Tools/TrafficBench -- --sprint-2 --fleet-checks
dotnet run -c Release --project Tools/TrafficBench -- --sprint-2 --world-checks
dotnet run -c Release --project Tools/TrafficBench -- --sprint-2 --corridor-checks
dotnet run -c Release --project Tools/TrafficBench -- --sprint-2 --director-review --probe-choice 1 --seconds 375 --density 3000 --trace --outcomes --replay
dotnet run -c Release --project Tools/TrafficBench -- --sprint-2 --director-review --probe-choice 1 --seconds 375 --density 3000 --trace --outcomes --forward-view --solo police --no-initial-patrol
```

For owner QA, compare complete commutes with Solo off before testing individual powers. Record whether a maneuver changed speed, lane, route or parking choice. Save the F9 log before restarting. Test on the approach to WestFarm with the path clear and then with a vehicle obstructing the gate. After a safe start, Clear must allow the herd to finish.
