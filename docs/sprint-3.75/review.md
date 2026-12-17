# Breakwater • owner driving review

Sprint 3.75 · epic #97 · ready for hands-on review · merge held

[As-built survey](as-built.png) · [Approved plan](README.md) · [Freeways and freight](freeway-checks.md) · [Street, venue and rail checks](physical-qa.md) · [Population and throughput](active-matrix.md) · [Execution record](execution.md)

## Begin here

Use the executable in the latest handoff folder. The standalone Windows player defaults to Breakwater in a 2564 × 990 window. The first load prepares the static scene and warms traffic. Begin with seed 197, 3,000 active and Director off. Select all three route policies on separate starts before turning up the Director. Leave at least one test at the normal 5,000 and one at heavy 10,000. The 1,000 preset is diagnostic only. The road population counts moving or physically queued road drivers plus trips released from a separate finite supply. Cars in stalls, awaiting a gap or in distant parking storage do not satisfy that target.

- **F3** opens diagnostics, visits and the Garage / Lot / Place GPS picker. Choose a destination and Route, then Clear to work to resume. Only the marked work bay finishes the commute. **M** shows the regional map. **F9** controls the Director. **F10** shows rail operations.
- **Opening commute.** Leave Juniper for Crown. Compare the Perimeter and Spine, High, and Milk via Creamery. At the fin tower turn south onto Finch. The lot is on the right, mirrored from the first schematic. Find a clear bay and hold the car straight and still. Record wrong turns, blocked lanes, parking waits and the time to actually park.
- **Spine Express.** From the southern gateway choose the left lane before B. Verify advance warning for B, 11 and S. Try a destination at a bypassed interchange. Check physical separation, legal recovery beyond the exit, and how a slow car changes the choice. Try the same trip on the general lanes.
- **The Narrows.** Take airport to Bowl in both directions around the Perimeter, then use Spine. Watch for early route signs and the two lane reductions. Try Coast → Wash, north ring → airport, and both cross-stream movements. Report if a sign commits you too late or a lane cannot discharge.
- **Local friction.** Try the Cartwheel unsignalized left, a missed turn in Crown, a parallel parker on Ash, an apartment exit, a sharp single-file turn and both circle sizes. Find a route around a stopped train at Milk. Use the hospital and the Bowl as separate destinations. Drive into a garage, climb at least two levels, park, descend and rejoin. Check access for all five decks.
- **Off pavement.** Take Kite, the beach, cliff bore, Radio pass, golf bridge, construction fence and cemetery. Try a shortcut over grass or sand. Confirm collision and recovery match the terrain and the camera is usable.
- **Compatibility.** An explicit `-commute-sprint-2` selects the old regional fixture. Use `-breakwater` for automated new-world launches. `-commute-deadline 1800` is a test budget. `-commute-garage-wave -commute-window 300` releases 200 real occupants from each downtown garage into a five-minute request window. `-commute-dwell` takes simulated seconds. Opening duration and difficulty remain campaign choices.

## Measured evidence

All results below are specific to the stated fixture. The tool exports actual route geometry with `--breakwater --breakwater-world --export-atlas Logs/current.json`. Run `python docs/sprint-3.75/as-built.py` from the project root to refresh the map. The diagram overlays representative free-flow lane searches. Buildings, some private drives and vertical detail are omitted.

### Windows • Juniper checkpoint

Ryzen 9 5950X, RTX 3070 Ti, Windows Unity player, seed 197, 2564 × 990, Director disabled, 600 warmup ticks. Sequential fixed-camera 60-second audits with concurrent development and headless work on the machine. Zero ticks below target, unsupported vehicles, elevation mismatches, visible removals or proxy errors across these three runs. Mean step is CPU time inside traffic, p95 is an observed frame duration. The original wall clock included warmup. The independent run clock excludes preparation. A fraction of a second of startup catch-up is visible in the fixed clock.

| Target | Minimum road-active | At finish | Simulated / measured seconds | Mean step ms | Frame p95 ms | Journeys |
|---|---:|---:|---|---:|---:|---:|
| 3,000 light | 3,000 | 3,020 | 60 / 59.698 | 6.99 | 14.35 | 462 |
| 5,000 normal | 5,000 | 5,020 | 60 / 59.710 | 10.98 | 19.71 | 726 |
| 10,000 heavy | 10,000 | 10,020 | 60 / 59.717 | 23.28 | 39.91 | 1,283 |

The 20 additional arrivals onto the road in each run came from actual scheduled departures. Each run ended with 1,226 facility-owned cars outside the active count. Heavy traffic held simulation time but the slow frames may still feel rough. These checks do not establish sustained GPU cost everywhere, nor that long queues always drain. See [active matrix](active-matrix.md) for hour-long headless observations, severe waits and follow-up changes.

### Physical driving • seed 197

Creamery player, manual physics input script at requested 20×, no Director, same world and target, 1,800 simulated second cap and 180 s progress watchdog. The car obeys signals, uses steering, throttle and brake and cannot improvise like a human. Each policy gets a fresh start. Local log names start with `creamery-`.

| Route | Distance travelled | Outcome |
|---|---:|---|
| A Freeway | 11.63 km | Parked at 1,791.8 s. One incident and recovery. Long residential and final approach queues. |
| B Arterial | 8.17 km | Parked at 1,424.0 s. One incident and recovery. High was faster despite a long left-turn queue. |
| C Backroads | 1.07 km | No finish. Contact and blocked connectors at the school. No route progress at 793 s. |

The old Commutes preview stalled near the Spine exit at 9.10 km. Later builds split the two Crown movements and added access in Juniper. In a separate empty-road control on Concourse the arterial and farm scripts parked at 787.0 and 874.2 seconds. Neither the low-density times nor the GPS estimates substitute for the primary matrix. The original 900 s countdown is a comparison point, not a fixed opening-level acceptance rule.

### Independent checks and limits

- **One-world consistency.** The compiler fingerprints road and lane geometry, legal turns, parking and station approaches by geographic tile. A single-lane test changed two of 1,066 tile records. The cached and clean manifests agreed. The top-level graph still bakes globally. This is not live editing or fully streamed city loading.
- **High ground.** An offline sweep excluded every lane and connector below each of +5, +9 and +13 m. It retained routes between home and work in both directions. Water physics and campaign weather are deferred.
- **Parking.** A 3,000-ambient departure stress run on an intermediate build drained 1,000 parked identities by 4,218 s. The window controls requested starts, not arrival deadlines. A separate 350-ambient diagnostic exercising frequent returns recorded 759 physical parking arrivals, 262 returns home and 56 retries in 2,700 s. A single-file check measured 5.35 s for a quick park, 10.90 s for repeated attempts and 13.40 s with Director hesitation. These results cover scripted trajectories and logical occupancy. Wheel clearance, side swipes and the quality of reversing still need human review.
- **Director and replay.** Ninety seconds of connector-aware legal probe motion at 3k arterial, 5k freeway and 10k backroads gave matching physical and guidance traces between intensity zero and disabled. Repeated enabled probes also matched. The initial 10k enabled probe failed its activation requirement with zero starts at the 900 s deadline. ETA was already far beyond the deadline, so the relief policy applied. A separate 1,800 s budget run produced seven starts with matched replay. Neither run proves the Director caused incremental human travel time. Keep #81 and #96 open.
- **Coverage.** The old region remains selectable, including its diagnostics. EditMode and PlayMode suites passed during construction. Rerun on the intended merge head and record the results. Venue attendance surges, final art, campaign progression, weather and advanced damage are outside #97. Keep #47/#48 open for the event phase.

## Reproduction

From PowerShell in the project root:

```powershell
./Tools/ValidateBreakwater.ps1 -Seconds 600 -Endurance -ParkingWave
./Tools/ValidateBreakwater.ps1 -WindowsOnly -Player './Builds/Breakwater-Juniper/BeThereInFive.exe' -Seconds 60
dotnet run --project Tools/TrafficBench -c Release -- --breakwater --director-review --connectors --density 10000 --probe-choice 2 --seconds 90 --deadline 1800 --replay
```

Point the Windows command at a player containing the current diagnostics. It requires the post-warmup timer. The individual commands were developed against multiple versions. Keep new results separate from the table above. The release decision still requires owner Windows QA and approval.
