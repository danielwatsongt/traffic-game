# Sprint 1 execution record

Human approval received for epic #14. The implementation branch starts at
a144cc1, the Sprint 0 PR #12 merge. GitHub lists #13 and #15–#22 as native
children of #14. All ten issues are on project 4.

## Approved sequence

1. #16 Define and measure the seeded 4 × 4 km connected road hierarchy.
2. #20 and #15 Fit road grades and build directional freeway interchanges.
3. #18 Add and validate junction controls, lane connections and geometry.
4. #17, #19 and #13 Fit sidewalks, static parking and district frontage to the
   finished roads, with shared clearances and seeded placement.
5. #21 Tune class-based traffic and validate natural congestion with the
   director disabled before checking compatibility with the existing director.
6. #22 Run physical commutes, endurance audits, matched performance runs and
   Windows build verification. Keep one current build and capped diagnostics.

Use the existing lane bake, traffic simulation, player physics, GPS, Unity
geometry and fixed-step validation. The playable and headless city must share
one definition. Keep a 4 × 4 km footprint and roughly 5 km freeway, with
80–120 km surface centerline and 150–250 junctions as design targets. Include
three distinct commutes and continuous free driving. Keep existing gameplay
scope. Benchmark 1,000, 3,000 and 5,000 NPCs, with 3,000 playable and 5,000
stress. The available Ryzen 9 5950X / RTX 3070 Ti differs from the 1070 Ti
target. Deliver one ready-for-review PR with Closes #14 and human QA pending
before merge.

## Progress

- Worktree created from the merge. The Sprint 0 checkout and its local settings
  files were preserved. Sprint 0 remains available as an explicit regression
  fixture while implementing the shared Sprint 1 generator.

### Road network and validation progress

The default candidate has 198 junctions, 215 graph nodes, 96.70 km of surface
centerline, 4.75 km of freeway, four districts, and 816 lanes. All nodes are
reachable from home and can reach home. The headless world check also passed
seed 23 with 11 blocks (148 junctions, 83.28 km surface) and seed 812 with
14 blocks (221 junctions, 102.52 km surface). The sparser configuration trades
two junctions below the design range for larger blocks. All three configurations
produce distinct arterial, freeway, and backroads choices, with fixed commute
anchors and freeway length.

The initial Windows city build passed 14 Edit Mode and 3 Play Mode tests. It
completed the following director-off reference drives using the unchanged
20 ms physics and 50 ms traffic cadence. These runs preceded the final turn
pockets, constrained parking and batching pass.

| Route | NPC target | Physical distance | Simulated duration | Incidents |
| --- | ---: | ---: | ---: | ---: |
| Arterial | 300 | 3.98 km | 437.0 s | 0 |
| Freeway | 700 | 5.64 km | 358.9 s | 0 |
| Backroads | 700 | 4.97 km | 599.9 s | 0 |

Earlier headless runs showed long holds when demand concentrated on the same
commute corridor. Class-based following, dispersed origins and destinations, and
ordinary rerouting after a prolonged downstream blockage are now in the city
simulation. The Sprint 0 fixture retains its original driver tuning.

### Integration findings

The first turn-pocket candidate caused a 700-NPC freeway drive to stall before
the west interchange. The major signal could hold the ramp route while an
opposing turn and the player occupied the same crossing. Separating access from
that signal let the next candidate finish both freeway directions and the
arterial and backroads commutes without incidents. The westbound drive
performed three physical reverse maneuvers. It finished without a recovery.
The director-enabled arterial run finished after one incident and one recovery.

| Director-off candidate route | NPC target | Physical distance | Simulated time |
| --- | ---: | ---: | ---: |
| Arterial | 300 | 3.99 km | 436.1 s |
| Freeway eastbound | 700 | 5.59 km | 303.1 s |
| Freeway westbound | 700 | 6.40 km | 473.6 s |
| Backroads | 700 | 4.73 km | 523.0 s |

A fixed-step curb exercise matched at 1× and a requested 100× with 1,036 steps,
20.7 simulated seconds and 106.5 m in both runs. The short route ends at the
upstream access fork, so it covers a shorter physical path than Sprint 0's
curb exercise. The 700-NPC physical audit reached 30 simulated minutes with
3,646 completed journeys, zero unsupported pavement samples or elevation and
proxy alarms, and 0.008 m maximum sampled elevation error.

### Early comparable rendered samples

The 1280 × 720, D3D11, 1× samples use ten observed seconds after initial traffic
fill and look over junctions near the western commute area in the respective
cities. They include the 120 FPS cap. At high targets these short samples hit
different actual populations, so they illustrate frame cost and spawn ramp-up
rather than matched steady-state capacity. Long headless audits assess
populations after they settle.

| Target | Sprint 0 active / p95 / peak working set | Sprint 1 candidate active / p95 / peak working set |
| ---: | --- | --- |
| 1,000 | 1,000 / 8.70 ms / 280.6 MiB | 1,000 / 8.69 ms / 432.3 MiB |
| 3,000 | 2,479 / 8.69 ms / 285.2 MiB | 2,999 / 8.70 ms / 434.6 MiB |
| 5,000 | 2,479 / 8.69 ms / 286.3 MiB | 3,436 / 8.70 ms / 435.0 MiB |

Rendered inspection covered neighborhood, commercial, downtown and freeway
views. It found thin coverage in some block interiors. The handoff layout adds
a spatially bounded infill pass with footprint and reserved-site checks.
Freeway terminal approaches now have dedicated outer acceleration and exit
segments with signed lane drops. These auxiliary lanes are at the corridor
terminals. Interior freeway interchanges are outside the current layout.

## Handoff

The final layout has 200 junctions, 219 graph nodes, 832 lanes, 96.88 km of
surface centerline, and 4.75 km of freeway. All 219 nodes are reachable in
both directions from home. The extra freeway approach nodes serve marked
auxiliary lanes. The final repeat checks also passed seed 23 at 11 blocks
(150 junctions and 83.45 km surface) and seed 812 at 14 blocks (223 junctions
and 102.69 km surface). Both passed short physical audits with zero
unsupported pavement or proxy alarms.

The Windows archive is `Builds/BeThereInFive-Sprint1-Windows-x64.zip`
(39,314,072 bytes). Its SHA-256 is
`2d776dcdfb8ed8232be128254d826ed497e84952fdef6452595aa60217448655`.
A fresh extraction passed both smoke phases, including throttle, scene
reload, and GPS startup. On this PC the smoke run generated 27,833 world
objects in 1.23–1.29 seconds. The retained uncompressed player is
`Builds/BeThereInFive/BeThereInFive.exe`.

The built city with auxiliary lanes finished both 700-NPC freeway drives
(331.8 s eastbound and 468.0 s westbound) with zero traffic incidents. The
300-NPC arterial finished in 488.1 s with zero incidents. The 700-NPC
backroads run finished in 398.2 s with one incident and zero recoveries.
The final recovery guard checks player clearance before switching a
physical incident back to model-driven movement. Its purpose is to keep a
stationary player from repeatedly triggering the same incident during rejoin.

The single ready-for-review PR is #23. Human QA covers subjective handling,
navigation comfort, roadside clearances, both ramp approaches, and the
1070 Ti performance target. Keep the PR open until that review.

### Final endurance and limitations

The director-off model ran 30 simulated minutes at each target. Every case had
zero illegal transitions, position jumps, heading deviations, or footprint
overlaps. The Windows observer also ran 30 simulated minutes each at 700 and
3,000 NPCs with zero unsupported pavement, elevation alarms, proxy alarms, or
physical incidents. It recorded 3,738 and 8,208 trips respectively.

| NPC target | Active at 30 min | Completed trips | Longest stop | Model tick p95 |
| ---: | ---: | ---: | ---: | ---: |
| 300 | 300 | 1,976 | 86.6 s | 0.165 ms |
| 700 | 700 | 3,847 | 125.1 s | 0.213 ms |
| 1,000 | 1,000 | 4,859 | 113.5 s | 0.327 ms |
| 3,000 | 3,000 | 8,217 | 146.6 s | 1.265 ms |
| 5,000 | 5,000 | 8,538 | 128.8 s | 1.816 ms |

The headless 5,000-target run briefly had a minimum of 2,991 vehicles during
initial fill. Treat 5,000 as a stress case. The short final rendered samples
at 1,000, 3,000 and 5,000 targets reached 1,000, 3,000 and 3,533 active
vehicles, with p95 frame times of 8.70, 8.73 and 8.77 ms. Peak working sets
were 438.4, 441.2 and 443.0 MiB. Baseline and final used the same resolution,
renderer, cap and observation duration. The scene, viewpoint content, and
high-density active counts differ, so GPU performance conclusions require
target-hardware testing.

With the existing director enabled, the 700-NPC freeway completed in
407.8 s with zero incidents. The scripted arterial and backroads cases
stalled after contact with traffic. In the arterial reproduction, the guard
reduced repeated incidents from 90 to 2, and the car continued for roughly
1.5 km before a second blockage at a signal. The fixed-route validation
driver could not clear that blockage or the backroads blockage. This
remains a manual QA case, particularly for yielding, passing, and GPS
rerouting after a collision. The primary traffic and routing acceptance
runs disable the director.

A separate rendered 10× stress run reached 5,000 active NPCs in both builds.
Over 360 simulated seconds, Sprint 0 completed 1,160 trips with 26.02 ms
frame p95 and 297.3 MiB peak working set. Sprint 1 completed 2,493 trips
with 20.49 ms frame p95 and 445.0 MiB peak working set. Both had zero
unsupported pavement and proxy alarms. The Sprint 1 camera tracked 239
nearby proxies at the final sample compared with 840 in Sprint 0, so this
comparison includes a smaller local rendering workload in the new city.
The results came from the Ryzen 9 5950X and RTX 3070 Ti.

The final Unity suite passed all 15 Edit Mode and 3 Play Mode tests. It
includes alternate seeds, turn and ramp collider coverage, explicit
opposing-traffic progression through a parking chicane, and lower sustained
sidewalk speed than asphalt. The validated build and bounded representative
captures are ignored local artifacts. The intermediate staging build was
removed after its validation processes exited.
