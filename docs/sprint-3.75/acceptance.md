# Breakwater • implementation and acceptance

17 December 2026 · #97 · [PR #131](https://github.com/danielwatsongt/traffic-game/pull/131) · [Driving guide](review.md) · [As-built survey](as-built.png)

Use the **Layover** Windows player, built from simulation revision c4d27d8. The owner completed exploratory human QA and approved Sprint 3.75 for merge. Traffic, routing, intersections and lane utilization carry forward to #118. No Sprint 3.85 implementation is included. The matrix still calls for 3,000 light, 5,000 normal and 10,000 heavy concurrent road vehicles. A vehicle physically waiting on a road or junction counts. A pending departure, parked body, inactive proxy or displaced driver does not. The ambient supply is independent of actual scheduled departures. No lower release target is proposed.

## Freight and routing fixes

The 404-node Station run uncovered two local failures that a citywide throughput total concealed.

- At 3k, driver 568 held a reservation for approach 169 but missed the only outside lane into the turnaround. There was a queue behind a stationary vehicle in 1189 while 1190 continued flowing. A driver holding a real reservation now prepares for the boundary return as a diverge and keeps room to change lanes. On the isolated repeat the 940 and 941 connectors both discharged in the 1,440–1,560 s window.
- At 5k, two trucks queued on a 36.7 m two-way block between Cold Store and Produce. The trailers on 398 and 399 held the opposite intersections closed. The fix preserves room beyond the cab for a stopped leader and the rear of a rig. The isolated regression holds both directions externally for 15 s, then releases them. Both cleared in 38.5 s. In the next 5k city run the two links discharged 7 / 9, 7 / 8, 7 / 5, 7 / 8 and 7 / 8 drivers in five consecutive 120 s windows ending at 1,920 through 2,400 s.
- Yard, abb3fca, then exposed another long stop at Layover Circle. Driver 9041 on 266 required an entire 17 m rig to fit within a 12.7 m arc before entering it. An isolated loaded tractor reproduced this with empty roads. Layover checks the empty arc, reservations, conflicts and free space beyond it. The same fixture rejected entry with blocked onward lanes and crossed 10.4 s after release.

These are specific reproductions and fixes. Other long stops remain. [Earlier snapshots and trace instructions](active-matrix.md) include the 402-node study. The [driving guide](review.md) records uncompleted drives, activation misses, mixed-fleet limits, garage delays, population accounting and differences between builds. Keep #118 behind its own approval gate.

## Layover Windows player

Unity 6000.6.12f1, Windows, Ryzen 9 5950X, RTX 3070 Ti, 2564 × 990, traffic seed 197, Director off. Sequential rendered 120 s runs with initial 600-tick warmup, a fixed audit camera at node 36 and concurrent development tests. The application samples a rolling window of 2,048 frames. Working set comes from external Windows process sampling. Preparation is the traffic warmup after scene loading. Assembly and player data are local to the workspace. The complete player folder occupied 105,537,281 bytes.

| Requested | Minimum active | Active at end | Measured s | Mean step ms | Frame p50 / p95 / p99 ms | Preparation s | Peak MiB | Journeys incl. warmup |
|---:|---:|---:|---:|---:|---|---:|---:|---:|
| 3,000 | 3000 | 3054 | 119.695 | 4.969 | 8.33 / 8.94 / 9.95 | 2.786 | 1075 | 715 |
| 5,000 | 5000 | 5053 | 119.700 | 6.858 | 8.33 / 10.79 / 12.87 | 3.562 | 1079 | 1126 |
| 10,000 | 10000 | 10054 | 119.697 | 12.762 | 8.33 / 18.34 / 19.43 | 6.152 | 1074 | 1847 |

The run clock excludes preparation. A small phase offset comes from fixed-step clock catch-up. Zero ticks below the requested count and zero unsupported, elevation, proxy or visible-removal failures across the three runs. A 50 ms traffic step budget and smooth rendered frames are distinct criteria. Do not extrapolate from a fixed camera to all neighborhoods. The audit has no separate GPU-frame or VRAM profile.

At 10,000, traffic decisions took 5.66 ms and motion 3.48 ms of the mean 12.76 ms step. At the end 10,054 road actors were simulated, with 1,149 visible and 84 drawn in detail. The earlier Station heavy run under competing workloads had a 61.89 ms frame p95. The Layover heavy run began after other automated workloads finished. The comparison cannot isolate a code improvement from CPU contention. All three final runs retained real-time pace without reducing population.

The player passed 213,302 road and connector samples, 1,906 express-barrier checks, 360 tunnel samples, 5,276 bay probes, 768 ramp and 1,136 approach samples. All 197 heads across 30 signals matched 929,280 movement states. It also passed the nine-gate rail audit, coast and water recovery, and work-lot audit. The work probe started with a vacancy and checks a stationary arrival. Exploratory QA did not specify coverage of full-lot release or every garage floor.

## CPU simulation and discharge

Seed 197, Release TrafficBench, Director disabled, fleet and schedules enabled. All rows are independent runs. Extra denotes scheduled drivers actually on the road, as minimum / median / maximum. Each row had the exact requested ambient count on every measured tick. Journeys exclude warmup. Below 0.25 m/s a car can accumulate stop time while still creeping. Step rate covers the simulation step only. The release period stops new supply. The final column before the hash counts vehicles still below the speed threshold for over two minutes after that period. No invalid motion samples, final time debt or ten-minute windows without journey completions. These invariants do not prove individual queues clear.

### Yard • 3,600 s at each density, then 300 s release

| Requested | Ticks at target | Extra | Journeys | Narrows / express exits | Max stop s | p95 step ms | Step rate | Road count at cut → after release | Still held | Motion hash |
|---:|---|---|---:|---|---:|---:|---:|---|---:|---|
| 3,000 | 72000/72000 | 0/495/814 | 9766 | 1646 / 154 | 1855.8 | 4.87 | 19.69x | 3449 → 2675 | 132 | `c500e249d62f5591` |
| 5,000 | 72000/72000 | 0/700/909 | 11974 | 2198 / 195 | 1507.0 | 7.58 | 11.53x | 5657 → 4865 | 439 | `e5c7a355978115c4` |
| 10,000 | 72000/72000 | 0/898/983 | 14461 | 3002 / 249 | 2917.1 | 15.55 | 5.44x | 10884 → 9922 | 868 | `08d6902590cdb912` |

### Layover • post-fix checks

The light and normal repeats used 3,600 s and 300 s release. The post-fix 10k trace covers 1,200 s and 120 s release. Keep the prior heavy hour separate. It predates the airport correction.

| Requested | Ticks at target | Extra | Journeys | Narrows / express exits | Max stop s | p95 step ms | Step rate | Road count at cut → after release | Still held | Motion hash |
|---:|---|---|---:|---|---:|---:|---:|---|---:|---|
| 3,000 | 72000/72000 | 0/490/814 | 9858 | 1650 / 144 | 567.0 | 3.89 | 21.90x | 3430 → 2712 | 146 | `a8493075fc6155d1` |
| 5,000 | 72000/72000 | 0/703/909 | 11955 | 2174 / 177 | 1507.0 | 6.37 | 12.82x | 5663 → 4884 | 138 | `bcfc5b352965a453` |
| 10,000 | 24000/24000 | 0/332/642 | 7341 | 1316 / 144 | 922.7 | 14.05 | 5.29x | 10642 → 10264 | 440 | `b3fcd1d6c94f9cca` |

At 3k the longest stop fell from 1,855.8 s to 567.0 s. No vehicle was held on the previously blocked 266 approach at the 1,800, 2,040 and 3,600 s samples. At 5k the long holds at cutoff were concentrated on the Perimeter and Exit 7, with 237 vehicles held over two minutes across the city. At 10k a queue remained at distributor 1317 approaching clover loop 908. In the 20-minute trace this included driver 15948, held for 469.2 s. The same driver in the earlier 10k Yard hour had reached 2,869.2 s at that location. During that hour 14,461 journeys finished, including 1,847 in the last ten minutes. This rules out a citywide standstill in that sample. It leaves a serious risk of local starvation. Keep the target and follow up with per-approach conflict, receiving-space and merge analysis. Do not certify long-term traffic stability or sign off the release on these results alone.

## Determinism and compatibility

Two 60 s traffic runs matched at each requested density. The separate 90 s Director fixtures used a 1,800 s test deadline, legal connector observations, intensity 100, Arterial / Freeway / Backroads respectively, followed by replay. These are system tests with different route inputs across densities. They cannot measure what the same human driver would have experienced.

| Requested | Ambient ticks | Motion hash | Director starts | Decision hash |
|---:|---|---|---:|---|
| 3,000 | 1200/1200 | `e7dd9caa34f10b71` | 7 | `24bd71bb777e6fb1` |
| 5,000 | 1200/1200 | `4143eb317e28a7ce` | 8 | `d6832c0180b4efc5` |
| 10,000 | 1200/1200 | `dd290cc559f259dc` | 7 | `4975ebf4e7d3b753` |

Unity EditMode passed 154/154, including the footprint regression. PlayMode passed 39/39. The final validation harness passed the world, package, metro, freight rail, freeway, directions, priority, curb, mixed fleet and population checks. The old world remains a separate selectable fixture. Its headless world, rail service, rail powers and layout checks passed during construction. Existing #47 / #48 special event work remains open. Green Means Go, weather, campaign design, visual replacement and advanced damage are outside this PR.

## Reproduce

Use [ValidateBreakwater.ps1](../../Tools/ValidateBreakwater.ps1) as shown in the [driving guide](review.md). For the post-fix trace add `--trace-lanes 266,842,843,398,399,1189` to the active matrix command. Logs are local build products. The final validation directories were `Logs/Breakwater-20261217-125249-475` for the .NET harness and `Logs/Breakwater-20261217-125318-048` for Windows. The longer runs are in `Logs/yardchecks` and `Logs/circleafter`. Archive the build, seed, inputs, trace and runtime fingerprint together. Do not compare integer lane IDs across different city versions.
