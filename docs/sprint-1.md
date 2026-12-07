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
