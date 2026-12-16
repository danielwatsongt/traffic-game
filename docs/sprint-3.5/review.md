# God's Toolbox · Owner review

[Approved plan](plan.md) · [Evidence](evidence.md) · [Signal diagnosis](signals.md) · [Rail results](rail.md) · [Workplace and crossings](world.md) · [Execution](execution.md)

## Play a commute

Launch `Builds/Sprint35-QA/BeThereInFive.exe` in the Sprint 3.5 worktree. The normal regional deadline is still 15 minutes. At Work follow signs into the employee lot. Find an open bay, park completely inside in either direction and stay still for 1.2 seconds. Crossing the old arrival zone no longer stops the clock.

Start with traffic seed 197 and try Freeway twice at the same population. Use the shoulder, take the open lane, ignore a bad detour and see whether the Director makes you change your mind. Repeat Arterial and Backroads. For comparisons use the same route, start, population, traffic and world seeds, parking settings and driving style. Record entrance time as well as final time. A changed route or collision can dominate the result.

### Controls

| Key | What to try |
|---|---|
| F9 | Compare disabled, 0, 50 and 100. Inspect the Powers, Effects and Feed tabs. Export the log before restart. |
| F9 → Clear and Solo → Trigger Now | Isolate a power. Requests wait for an eligible opportunity. The controls for points, cooldowns and gameplay relief cannot create missing infrastructure. |
| F3 | Inspect fleet, crossing sites, farm radius, parking occupancy, bay intent and garage queue. Change the collection schedule or truck count before restarting. |
| F3 then P | Explicit developer pursuit test. Try a straight road with space behind the camera. With no eligible hidden approach, the debug panel gives a reason. Default timeout is 30 s. Restart to repeat. |
| F4 | Capture the world and traffic seed, simulated time, pose, nearby driver and stop reason. F5 pauses while the overlay is open and F6 pins a vehicle. |
| F10 | Check natural freight and trolley service, station and block state. Use F9 for Director timing tests. |
| R | Restart after closing settings. Verify that active interventions, occupancy, identity and pending maneuvers reset. |

Solo affects Director arbitration. Ordinary service, pedestrians, trains, riders, parking and natural characters continue. Disable the Director during an event and allow time for committed traffic to clear. A train cannot disappear or shorten in sight.

## Scenarios

1. **Freeway.** Compare open approach lanes with D1 and Creekside barriers. Change lanes repeatedly near a scheduled signal. On roads 182 and 186 try to beat a slowdown or pass it. A motorcycle may split only with physical room and a return path. Try a police break with two through lanes and clear braking distance. A lack of eligible riders or staging routes is a legitimate rejection.
2. **Backroads.** Check both fenced pastures at WestFarm, the grade crossing, the narrow ravine bridge and the light line. Try cutting through a gate and driving along an accessible rail approach. Check that GPS offers supported exits. Cattle belong near cattle pasture. Look for deer at rural cover away from it.
3. **Arterial.** Compare H2 freight and L1 light rail. Test the seven rail powers individually. Wait through the last wagon or trolley and check lowering, release, opposing service and queue discharge. Freight needs considerable dispatch lead. No grade crossings are expected on the standard Freeway path.
4. **Residential streets and downtown.** Compare collection day 197 with ordinary day 198, or override the schedule in F3. Check repeated pickups, passing, a displaced parked car and recovery of a rammed vehicle. Watch a late walker enter at a compatible green and turning cars yield. Observe amber, red and the next conflicting green.
5. **The regulars.** Look for Kevin (KEVIN), Barbara (B SAFE), Chad (BIGDAWG), Linda (LIVLAF), Gary (GARY) and Derek (SENDIT). Try Gary in a queue, Derek beside stopped traffic and Kevin in the lot. Zach (U MAD) has no ordinary or random Director deployment.
6. **Parking.** Try an empty lot, one space, full, a straddled pair and the last-space race. Use the Parking mode selector before requesting pressure. Try taking a space ahead of another car, reversing in and driving out before the dwell completes. Check that displaced vehicles change actual available space.

### Reproduce selected Windows tests

From the worktree in PowerShell, start one at a time. Logs use different names so runs remain comparable.

```powershell
$exe = "$PWD/Builds/Sprint35-QA/BeThereInFive.exe"
& $exe -commute-lot-check -commute-occupied 10 -commute-double-park -logFile "$PWD/Logs/owner-lot.log"
& $exe -commute-lot-drive -commute-density 0 -commute-occupied 9 -commute-director -commute-intensity 100 -logFile "$PWD/Logs/owner-race.log"
& $exe -commute-drive 1 -commute-traffic-seed 197 -commute-density 300 -commute-ignore-lights -commute-director -commute-intensity 100 -logFile "$PWD/Logs/owner-freeway.log"
```

The drive flags activate the steering script. Launch normally for human QA. The light-ignoring script still follows a fixed route, slows for vehicles and does not improvise shoulder or wrong-way passes. The road tests cannot establish how a human will react to the GPS, a pursuit, an escape route or an apparently unfair event. Please record any repeated unavoidable losses or permanent queues with the F4 overlay and F9 export. Human QA and explicit merge approval remain open.
