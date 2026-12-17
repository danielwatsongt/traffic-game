# God's Toolbox · Owner review

## Final Freeway pass

Windows player `Builds/Sprint35-Final/BeThereInFive.exe` was built from ee4b06d. Select Freeway, traffic seed 197, 3,500 NPCs, 100 intensity. Earlier builds and the [preceding roadblock trials](roadblock.md) are historical.

- Keep the three-to-two merge. With 328 fill ticks and 600 seconds of unmodified traffic, seven cars were stopped at the peak across roads 172?174. Of the cars observed stopped there, 244 went from 174 to 175. Three were stopped at the end. This shows ongoing discharge under load.
- Oncoming drivers have stable individual timing, direction and steering rates. Some brake in lane. Cautious ramp drivers favor the paved shoulder. A blocked line or a junction can prevent steering.
- Police prefer three to five followers across the approach. Room, braking distance, route and timing still govern the launch. Longer runs permit up to three side-to-side cycles. The four-follower test checks repeated crossings and at least three queued vehicles.
- A two-car Rolling Roadblock requires exactly two through lanes. Auxiliary exits remain usable. At the road 164 opening, the scripted 350 m run took 1.25 s longer with the pair, or 1.35 s longer with late braking.
- At 85 intensity and above, the Director can look beyond the first fork, consider a legal route up to 150 s slower and add up to 20 s of forecast cost per affected lane. The opening savings and decision-time requirements still apply. Use F7 to accept and F8 to decline.

### Fixed-path evidence

Two fresh TrafficBench replays of `Director-197-8090-627.txt` matched traffic, guidance and event hashes. One malicious card opened on lane 483 at 178.65 s with 20.1 s advertised savings. The alternative was actually about 15 s slower. The card closed 97 ticks later as decision lead ran out. The HUD repaint and acceptance were checked separately in a Direct3D 12 PlayMode fixture. The police queue grew by three and the recorded path bypassed it. A road 188 pair registered 2.30 s exposure. There were zero jumps or illegal movements in the replay.

A fixed path cannot measure a driver's response or prove additional commute time. Difficulty balancing remains in #81 after Sprint 3.75. GPS trust remains in #96.

[Approved plan](plan.md) · [Evidence](evidence.md) · [Signal diagnosis](signals.md) · [Rail results](rail.md) · [Workplace and crossings](world.md) · [Execution](execution.md)

[Density investigation and F9 capture](density-study.md) / [Earlier Director follow-up](director-follow-up.md)

[Human drives, recommendations and Wrong Way Traffic checks](human-qa.md)

[Encounter scheduling, clean-start instructions, matched results and F9 fields](encounters.md)

## Play a commute

Launch `Builds/Sprint35-Final/BeThereInFive.exe` in the Sprint 3.5 worktree. Set route, population, seed, intensity and overrides on the opening screen. The clock and car remain held until you press the green Start button. The normal regional deadline is still 15 minutes. At Work follow signs into the employee lot. Find an open bay, park completely inside in either direction and stay still for 1.2 seconds. Crossing the old arrival zone no longer stops the clock.

Start with traffic seed 197 and try Freeway twice at 3,000 vehicles. Heavy traffic is 5,000. Use lower populations primarily for isolated checks. Use the shoulder, take the open lane, ignore a bad detour and see whether the Director makes you change your mind. Repeat Arterial and Backroads. For comparisons use the same route, start, population, traffic and world seeds, parking settings and driving style. Record entrance time as well as final time. A changed route or collision can dominate the result.

### The Rolling Roadblock

Try a fast approach with clear road and two through lanes. The Director can select this automatically. For an isolated check use F9, Powers, The Rolling Roadblock, Clear and Solo, then Trigger Now. A visible open straight with no suitable cars can legitimately block staging. Look for Matching, Paired and Holding. Check the two NPC IDs, staged count, gap and player distance in the export. A full-strength hold should last seven seconds starting within 18 metres of both aligned cars. Try braking, taking a legal exit or getting around the outside. Displacement, conflicting traffic and an actual pass can cut the encounter short.

Use Freeway traffic break separately for the motorcycle. A long approach can be reserved while another vehicle effect is active. The officer needs both braking clearance and an available vehicle slot before starting. If clearance runs out, a staged officer can continue once to a suitable downstream stretch. Restore defaults before collecting an ordinary commute.

### Wrong Way Traffic

Use the latest build for fresh comparisons. Try turning against normal flow on a ramp or another connected street. F9 lists Wrong Way Traffic under Powers. Check the source lanes, approaching cars, physical encounter and any visibility or timing blocker. Already busy lanes can be left alone. Ordinary oncoming drivers can still react with the Director off.

### Freeway GPS check

Keep both halves of a matched pair on the same build. The current build includes the freeway GPS repair. Change through lanes near the cloverleaf and stay on the selected roads to D4. The route and ETA should stay visible. Try following the exit and, separately, continuing past it. Only the missed branch should start a recalculation notice. The navigation engine still updates legal guidance immediately when a lane becomes exit-only.

Export with F9. `GPS_SUMMARY` counts notices requested by the HUD and discarded detail rows. `GPS` records the simulation tick, route revision, matched lane, recovery, notice start, preference and next maneuver lane on navigation refreshes that change revision or start a notice. A notice can occur after the revision when the car physically takes a different branch. Other overlays may cover the HUD. The last 512 GPS records are kept separately from pose samples.

### Controls

| Key | What to try |
|---|---|
| Esc | Pause or resume driving. With the large map open, Esc closes the map first. The pause screen also has Quit game. |
| F9 | Compare off and 100 first. Inspect Powers, Effects and Feed. Export after each run before restarting. Driving samples are recorded even while disabled. |
| F9 → Clear and Solo → Trigger Now | Isolate a power. Check the selected power on the next simulation tick and twice per second for up to 30 seconds. Inspect Powers for the current blocker and Feed for Manual and Blocked entries. Resume first if the simulation is held. Cooldowns, budget, actor availability and physical constraints still apply. |
| F3 | Inspect fleet, crossing sites, farm radius, parking occupancy, bay intent and garage queue. Change the collection schedule or truck count before restarting. |
| F3 then P | Explicit developer pursuit test. Try a straight road with space behind the camera. With no eligible hidden approach, the debug panel gives a reason. Default timeout is 30 s. Restart to repeat. |
| F4 | Capture the world and traffic seed, simulated time, pose, nearby driver and stop reason. F5 pauses while the overlay is open and F6 pins a vehicle. |
| F10 | Check natural freight and trolley service, station and block state. Use F9 for Director timing tests. |
| R | Restart after closing settings. Verify that active interventions, occupancy, identity and pending maneuvers reset. |

Solo affects Director arbitration. Ordinary service, pedestrians, trains, riders, parking and natural characters continue. Disable the Director during an event and allow time for committed traffic to clear. A train cannot disappear or shorten in sight.

## Scenarios

1. **Freeway.** Compare open approach lanes with D1 and Creekside barriers. Change lanes repeatedly near a scheduled signal. On roads 182 and 186 try to beat a slowdown or pass it. A motorcycle may split only with physical room and a return path. Try a police break with two through lanes and clear braking distance. Start without a patrol nearby. The Effects panel should show the officer approaching, then becoming ready before activation. An adjacent exit lane stays open. A visible entry or insufficient braking distance can rule out dispatch.
2. **Backroads.** Stop within 150 m of the WestFarm gate, clear the crossing path, then request Animals. A road match is optional at a standstill. Check both fenced pastures at WestFarm, the grade crossing, the narrow ravine bridge and the light line. Try cutting through a gate and driving along an accessible rail approach. Check that GPS offers supported exits. Cattle belong near cattle pasture. Look for deer at rural cover away from it.
3. **Arterial.** Compare H2 freight and L1 light rail. Test the seven rail powers individually. Wait through the last wagon or trolley and check lowering, release, opposing service and queue discharge. Freight needs considerable dispatch lead. No grade crossings are expected on the standard Freeway path.
4. **Residential streets and downtown.** Compare collection day 197 with ordinary day 198, or override the schedule in F3. Check repeated pickups, passing, a displaced parked car and recovery of a rammed vehicle. Watch a late walker enter at a compatible green and turning cars yield. Observe amber, red and the next conflicting green.
5. **The regulars.** Look for Kevin (KEVIN), Barbara (B SAFE), Chad (BIGDAWG), Linda (LIVLAF), Gary (GARY) and Derek (SENDIT). Try Gary in a queue, Derek beside stopped traffic and Kevin in the lot. Zach (U MAD) has no ordinary or random Director deployment.
6. **Parking.** Try an empty lot, one space, full, a straddled pair and the last-space race. Use the Parking mode selector before requesting pressure. Try taking a space ahead of another car, reversing in and driving out before the dwell completes. Check that displaced vehicles change actual available space.

### Reproduce selected Windows tests

From the worktree in PowerShell, start one at a time. Logs use different names so runs remain comparable.

```powershell
$exe = "$PWD/Builds/Sprint35-Final/BeThereInFive.exe"
& $exe -commute-lot-check -commute-occupied 10 -commute-double-park -logFile "$PWD/Logs/owner-lot.log"
& $exe -commute-lot-drive -commute-density 0 -commute-occupied 9 -commute-director -commute-intensity 100 -logFile "$PWD/Logs/owner-race.log"
& $exe -commute-drive 1 -commute-traffic-seed 197 -commute-density 3000 -commute-ignore-lights -commute-director -commute-intensity 100 -logFile "$PWD/Logs/owner-freeway.log"
```

The drive flags activate the steering script. Launch normally for human QA. The light-ignoring script still follows a fixed route, slows for vehicles and does not improvise shoulder or wrong-way passes. The road tests cannot establish how a human will react to the GPS, a pursuit, an escape route or an apparently unfair event. Please record any repeated unavoidable losses or permanent queues with the F4 overlay and F9 export. Human QA and explicit merge approval remain open.
