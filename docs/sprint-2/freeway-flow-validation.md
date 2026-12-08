# Sprint 2 continuous freeway flow validation

The [before audit](freeway-engineering-audit.html) and [after lane atlas](freeway-geometry-after.html) show the same seed-197 regional world. The approved 6 � 6 km terrain, interchange sites and in-region freeway alignments are preserved. The atlas includes all seven interchange sites, the stack�D5 approach and the four external gateway pairs.

## Built geometry

- Both original through lanes retain their side and 90 km/h design speed at every regional freeway port. The only shared receivers are marked two-stream tapers. The legal-lane graph has no three-approach receiver and no swept-path conflicts between different approach lanes with different receiving lanes at freeway ports.
- Each cloverleaf direction has a collector�distributor through lane with separate loop and outer ramp additions, tapers and exit pockets. Its combined flow enters a freeway auxiliary lane before sharing the outside mainline lane. At the stack, the ordinary successive mainline tapers are about 350 m apart by design station. On B east, the second ramp initially receives its own lane, tapers into the auxiliary lane, and the auxiliary continues as the D5 exit. Through-bound traffic leaves the auxiliary upstream of the exit split. The flyover and return footprints were adjusted to preserve separation.
- Diamond departures have their own deceleration pockets and signal-side ramp storage. Entrances have separate acceleration lanes and moving tapers. The separately baked auxiliary lanes at the freeway tapers measure roughly 180�220 m before their taper connectors. Distances vary with the trimmed deck and curvature. The atlas lists each measurement.
- All external ports have two full-width freeway lanes. External arrivals and departures use independent off-map endpoints. NPC route searches exclude the player return ramps. The player returns bridge the external carriageways and join the inbound freeway through their own auxiliary. The off-map extensions place normal source and sink lifecycle events beyond visibility from the authored playable boundary.

## Matched traffic experiment

The same fixture and deterministic arrival schedule ran on baseline revision `3a2aad0` and on the revised source. It samples 44 directional entries, exits, collector�distributor tapers, cloverleaf returns, stack ramp movements and gateway sinks. Each local experiment offers one vehicle per stream every 7.75 s for 45 s, then every 2.35 s for 120 s, then every 14.25 s for 295 s. D3 has an additional run with the receiving lane physically obstructed during the sustained phase and arrivals spaced 3.4 s per stream. Vehicle demand was held equal across builds. At the recovery transition, outstanding offers that had yet to enter the test road were withdrawn. Vehicles already on the road stayed until discharge. Sensors measure local port service with open downstream boundaries unless a blockage is specified. The D5 exit case does not measure surface terminal spillback.

Data includes offered and admitted traffic, discharge per minute, lane occupancy and mean vehicle count, longest queue and its tail distance, accumulated time below 0.5 m/s per vehicle, speeds and stop events. Shared physical lanes have repeated occupancy values when several labeled demand streams use them. The cloverleaf return preserves the old three demand streams. The two distributor streams enter the revised final taper through a single staged feeder in offer order. Counts include start-up and discharge travel time, so per-minute figures are measured service rates for this fixture.

- [Before metrics by physical lane and demand stream](freeway-flow-before.csv)
- [After metrics by physical lane and demand stream](freeway-flow-after.csv)
- [Before speed traces and reported stop reasons](freeway-speed-profile-before.csv)
- [After speed traces, brake reasons and stop reasons](freeway-speed-profile-after.csv)

| Sustained case | Before vehicles/min | After vehicles/min | Additional observation |
|---|---:|---:|---|
| Cloverleaf A northeast return, shared receiver | 11.0 | 21.0 | From 0 / 0 / 11.0 to 10.0 / 5.0 / 6.0 by demand stream. Longest accumulated stop fell from 142.0 s to 6.9 s. |
| Stack A southwest to B east, affected auxiliary receiver | 11.5 | 20.0 | The two streams received 10.0/min each. The independent inside lane delivered 24.0/min with zero stops. |
| D3 A northeast entrance, shared receiver | 10.0 | 20.0 | Service split improved from 1.0 / 9.0 to 10.0 / 10.0. The longest accumulated stop fell from 115.75 s to 5.0 s. |
| D5 B east outside through lane | 0.0 | 23.5 | The exit also discharged 23.5/min. Both through lanes averaged about 80 km/h in the last 20 seconds. |
| Gateway 1 outbound, both lanes | 9.5 | 48.5 | Both outbound lanes carried moving traffic throughout saturation. In the reduced-demand phase both returned to 90 km/h. |

## Continuous-motion checks

1. **Empty through movement.** A single driver held 90 km/h across all 204 same-side connectors on the two mainline lanes. The trace records speed and brake reason at 0.25 s intervals. An additional 26 isolated entries or ramp links retained approach speed within the acceleration and curvature bounds of the fixture.
2. **Empty entrance.** Each of the ten diamond entries accelerated from its 55 km/h ramp and reached the freeway receiver without stopping. Final sampled speeds were 89.18�89.63 km/h. The trace includes the full ramp-to-auxiliary-to-receiver path.
3. **Two moving streams.** At the lower offered rate, the revised network recorded zero stops across all 44 experiments. At D3, streams averaged 89.36 and 85.83 km/h during the moving phase.
4. **Sustained competition.** Every revised stream discharged during the sustained-demand interval. D3 discharged 20 vehicles from each competing feeder in the two-minute window. The three labeled cloverleaf flows also continued discharging. Excess demand produced moving or stationary queues within the affected receiving lane.
5. **Independent adjacent lane.** During the D3 closure the two feeder queues reached 21 and 22 vehicles. The inner lane continued to discharge at 16.5/min and averaged 86.79 km/h with zero stops. The static movement test also checks distinct receiving lanes across every freeway port.
6. **Natural recovery.** After reopening D3 and lowering demand, both physical queues cleared. In the final 20 s the receiving approach, ramp approach and independent inner lane averaged 90.0, 86.31 and 90.0 km/h. Every other revised case also ended its reduced-demand phase with zero queued vehicles.

![Observed D3 speed profile during blockage and recovery](freeway-recovery-profile.svg)

The local scenarios model NPC motion on actual baked lanes at a 0.05 s time step. Human review of signage, ramp readability and sustained play at varied origin�destination mixes remains pending. This comparison does not establish rendered performance under general peak demand. The centerline clearance screen passed on seeds 197, 23 and 812. Unity passed 24 Edit Mode tests. The five other Play Mode tests passed in the full run, and the legal-movement pavement and guardrail sweep passed after the rail-clearance correction. The Windows player passed both smoke phases. Focused D1 northeast entrance and stack A northeast to B east drives completed with zero incidents.

## Reproduce

```powershell
dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --freeway-review Logs/FreewayReviewAfter
```

For the baseline, extract `Assets/Simulation` at `3a2aad0` to a separate directory and point the same runner at it.

```powershell
dotnet run --project Tools/TrafficBench -c Release "-p:SimulationSource=<absolute baseline Simulation directory>" -p:FreewayBaseline=true -- --sprint-2 --freeway-review Logs/FreewayReviewBefore
```
