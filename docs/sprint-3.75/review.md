# Breakwater • owner driving review

Sprint 3.75 · epic #97 · owner exploratory QA complete · approved for merge

[Latest test results](acceptance.md) · [As-built survey](as-built.png) · [Approved plan](README.md) · [Freeways and freight](freeway-checks.md) · [Street, venue and rail checks](physical-qa.md) · [Population and throughput](active-matrix.md) · [Execution record](execution.md)

## Begin here

Launch `Builds/Breakwater-Layover/BeThereInFive.exe` from its own folder. The standalone Windows player defaults to Breakwater in a 2564 × 990 window. The first load prepares the static scene and warms traffic. Begin with seed 197, 3,000 active and Director off. Select all three route policies on separate starts before turning up the Director. Leave at least one test at the normal 5,000 and one at heavy 10,000. The 1,000 preset is diagnostic only. The road population counts moving or physically queued road drivers plus trips released from a separate finite supply. Cars in stalls, awaiting a gap or in distant parking storage do not satisfy that target.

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

### Windows • Review checkpoint

Review at b56ea01 repeated the 60 s census on the same PC with later merge arbitration, two signed work entrances and concurrent development workloads. The three minimum active counts were exactly 3,000 / 5,000 / 10,000 with zero ticks below target and no reported elevation, proxy, support or removal errors. Measured 59.690 / 59.706 / 59.736 seconds. Traffic cost averaged 6.25 / 11.76 / 24.86 ms per step. Frame p95 was 14.67 / 20.67 / 40.28 ms. At 10k, decisions used 10.37 ms, motion 6.70 ms and occupancy 3.49 ms per step. At the final sample 1,116 cars were represented visually and 81 in detail. All active drivers continued to simulate. Preparation cost 12.59 s at heavy density. Street, work, rail and coast probes all passed.

### Windows • Station checkpoint

Station ran the same tests for 120 s at each density. Active minima remained exactly at the requested counts, including the 10k run, and there were zero unsupported drivers, proxy errors, elevation mismatches or visible removals. The player samples the latest 2,048 frames. The final 10k sample overlapped the editor and multiple validation workers, including the start of other headless runs. A p99 above 125 ms merits investigation even though simulation kept up to within 0.1%. Unity returned zero process and graphics allocation counters in this environment. The working set below comes from Windows process monitoring. There is no reliable VRAM or isolated GPU timing result.

| Target | End ambient + scheduled | Sim time / run time, s | Mean step, ms | Frame p50 / p95 / p99, ms | Peak working set, MiB |
|---|---|---|---:|---|---:|
| 3,000 | 3,000 + 54 | 120 / 119.711 | 7.19 | 8.36 / 17.49 / 19.44 | 1,075 |
| 5,000 | 5,000 + 53 | 120 / 119.696 | 12.66 | 8.40 / 17.83 / 21.49 | 1,072 |
| 10,000 | 10,000 + 54 | 120 / 120.103 | 29.80 | 38.72 / 61.89 / 125.33 | 1,075 |

### Physical driving • seed 197

Creamery player, manual physics input script at requested 20×, no Director, same world and target, 1,800 simulated second cap and 180 s progress watchdog. The car obeys signals, uses steering, throttle and brake and cannot improvise like a human. Each policy gets a fresh start. Local log names start with `creamery-`.

| Route | Distance travelled | Outcome |
|---|---:|---|
| A Freeway | 11.63 km | Parked at 1,791.8 s. One incident and recovery. Long residential and final approach queues. |
| B Arterial | 8.17 km | Parked at 1,424.0 s. One incident and recovery. High was faster despite a long left-turn queue. |
| C Backroads | 1.07 km | No finish. Contact and blocked connectors at the school. No route progress at 793 s. |

A separate 3k Harbor run parked on Freeway in 1,470.5 s while Backroads went just 1.14 km before its 1,800 s cap. Finch Backroads stopped in the turn at School at 1.05 km. At 334.2 s it reached the 180 s no-progress limit with no contact. A projected body overhanging the start of a road could be clamped to the lane endpoint, keeping the car ahead from clearing the turn. Station retains the true signed position, with a regression test.

The Station rerun on Backroads reached School at 140 s, physically reversed twice, cleared the turn and reached Milk. It finished in bay 7 at 1,238.0 s over 8.35 km, with one incident and recovery. The completion confirms a usable route. These drives span multiple builds and should not be used to rank the policies.

The old Commutes preview stalled near the Spine exit at 9.10 km. Later builds split the two Crown movements and added access in Juniper. In a separate empty-road control on Concourse the arterial and farm scripts parked at 787.0 and 874.2 seconds. Neither the low-density times nor the GPS estimates substitute for the primary matrix. The original 900 s countdown is a comparison point, not a fixed opening-level acceptance rule.

### Independent checks and limits

- **One-world consistency.** The compiler fingerprints road and lane geometry, legal turns, parking and station approaches by geographic tile. A single-lane test changed two of 1,066 tile records. The cached and clean manifests agreed. The top-level graph still bakes globally. This is not live editing or fully streamed city loading.
- **High ground.** An offline sweep excluded every lane and connector below each of +5, +9 and +13 m. It retained routes between home and work in both directions. Water physics and campaign weather are deferred.
- **Parking.** A 3,000-ambient departure stress run on an intermediate build drained 1,000 parked identities by 4,218 s. The window controls requested starts, not arrival deadlines. A separate 350-ambient diagnostic exercising frequent returns recorded 759 physical parking arrivals, 262 returns home and 56 retries in 2,700 s. A single-file check measured 5.35 s for a quick park, 10.90 s for repeated attempts and 13.40 s with Director hesitation. These results cover scripted trajectories and logical occupancy. Wheel clearance, side swipes and the quality of reversing still need human review.
- **Director and replay.** Ninety seconds of connector-aware legal probe motion at 3k arterial, 5k freeway and 10k backroads gave matching physical and guidance traces between intensity zero and disabled. Repeated enabled probes also matched. The initial 10k enabled probe failed its activation requirement with zero starts at the 900 s deadline. ETA was already far beyond the deadline, so the relief policy applied. A separate 1,800 s budget run produced seven starts with matched replay. Repeating the 1,800 s budget across the three densities on the Station simulation produced seven, eight and seven starts respectively, all with matched replay. Neither run proves the Director caused incremental human travel time. Keep #81 and #96 open.
- **Coverage.** The old region remains selectable, including its diagnostics. Final gameplay revision c4d27d8 passed 154 EditMode and 39 PlayMode tests. Venue attendance surges, final art, campaign progression, weather and advanced damage are outside #97. Keep #47/#48 open for the event phase.

## Authoring and inventory probes

`dotnet run --project Tools/TrafficBench -c Release -- --breakwater --publish-world Logs/BreakwaterPackage` exports road geometry, legal connecting curves, immutable content-addressed chunks, tile dependencies, named gates, places and physical bay coordinates. The index filename includes a SHA-256 checksum. Across seeds 197 and 311, the local export produced identical index F334AA0A…5180. 1,356 lanes plus 1,066 tiles used 9,633,534 bytes. The first export took 2,368 ms. The next reused all 2,422 chunks in 407 ms, excluding graph generation. Unity still constructs its own scene and road graph. Capture the runtime fingerprint alongside build and seed. Do not assume cross-runtime floating-point parity. The .NET manifest here was 419f14bcd2942cf8 and the Windows player printed 1cae06508f286b43.

Use `-commute-households 70 -commute-parking-focus Airport -commute-parking-share 65` to select a seeded household sample and first-choice destination distribution. Use a valid lot prefix such as Airport, Terminal, Bowl, G1 or Crown. Overflow still needs a free legal stall. This controls scheduled departures independently of the active target. In the 404-node Release test with 3,000 ambient drivers, a 300 s request window, 60 s dwell and those settings, 294 of 449 first household reservations were at Airport sites. In 3,600 s there were 1,929 facility departures, 894 arrivals, 313 home returns and 30 retry manoeuvres.

In the separate 1,000-car downtown wave on the same graph, 32 had departed at 270 s, 182 at 870 s, 387 at 1,770 s, 794 at 3,570 s and 954 at 5,370 s. All 1,000 had entered the road network at 7,038 s. A second run reproduced the final release. Outstanding requests peaked at 959. Request-to-road waits sampled each second had median 2,142.9 s, p95 5,011.9 s and maximum 6,982.4 s. Each deck released all 200 drivers. These measurements end at garage release, before outbound journey completion. Differences from the earlier 4,218 s result warrant review of downstream demand and the conservative aisle rules.

## Integration checklist

| Issues | Automated evidence | Remaining coverage and follow-up |
|---|---|---|
| #98–101 | [Survey](as-built.png), dry paths, street supports, bores, rail sweeps, farm exposure and actual Backroads trip | Ridge overtakes, cliff bypasses, herd timing. Old turnaround remains in the regression fixture only. |
| #94, #95, #102, #112 | Both priority turns, queued tractor, circles, signal states, signed directions and work entrances | Missed turns, permissive lefts, legibility, wrong-way recovery, turn indication and neighborhood delays. |
| #104, #47, #48, #115, #116 | Legal routes, parking probes, 676 home/job paths, physical coast checks, destination preference | Airport curbs, venue access, parking turnover, shortcut collision, morning and return queues. Event work remains with #45. |
| #105–109 | Stable identities, physical parking paths, stalls and ramps, 1,000 departures, timed curb maneuvers, home returns | Concurrent aisle behavior, impact recovery, reversals, very long departure tail, human driving across multiple levels. |
| #110, #117 | [Freight and express](freeway-checks.md), matched express runs, both Narrows waves, barrier sweep, rig contact and grade probes | Trailer and gore clearance at speed, slow leaders, owner GPS recovery and lane commitment. |
| #113, #114 | Opposing trains, platform calls, gap protection, forecast and [physical probes](physical-qa.md) | Drive all nine gates. Observe second-train warning and NPC behavior with and without Director orders. |
| #103, #111 | [Population](active-matrix.md), repeated census and Windows suites, legacy fixture checks and package export | Sustained play quality, route diversity, prolonged queues and frame-time tails. #118 has a separate planning and approval gate. |

## Reproduction

From PowerShell in the project root:

```powershell
./Tools/ValidateBreakwater.ps1 -Seconds 600 -Endurance -ParkingWave
./Tools/ValidateBreakwater.ps1 -WindowsOnly -Player './Builds/Breakwater-Layover/BeThereInFive.exe' -Seconds 60
dotnet run --project Tools/TrafficBench -c Release -- --breakwater --director-review --connectors --density 10000 --probe-choice 2 --seconds 90 --deadline 1800 --replay
```

Point the Windows command at a player containing the current diagnostics. It requires the post-warmup timer. The individual commands were developed against multiple versions. Keep new results separate from the table above. Owner accepted the city after exploratory Windows QA. Traffic, routing, intersection and lane utilization issues continue under #118.
