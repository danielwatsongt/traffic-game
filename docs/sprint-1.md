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

## Human QA remediation for PR #23

The earlier handoff above records the original QA candidate. The remediation
retains the existing corridor, commute anchors, marked lane reductions,
roadside furniture and parking chicanes. The interior freeway network and
demand redesign remain in epic #24.

### Findings and fixes

- The initial spawn exclusion filtered new NPC placements. It did not stop
  vehicles already in the 30-second traffic warm-up from reaching the
  player start. The player footprint now participates throughout warm-up.
  Nearby proxy activation checks the physical volume. The initialized scene
  also checks the player chassis against actual colliders and searches for
  supported, clear ground if the preferred pose is blocked. Backspace uses
  the same physical clearance test and can search out to 48 m.
- The traffic step previously marked every driver with no next lane as
  arrived at the end of its lane. That could retire an NPC on a freeway
  deck, at a junction or while the player was watching. The simulation
  now checks the intended destination and repairs incomplete routes.
  Trips reaching a destination in the player's vicinity extend from the
  current lane with the same driver ID. Completion and proxy range
  transitions have separate counters and one sample each. Proxy hysteresis
  keeps active bodies through the fog boundary.
- At each terminal the baked entrance and exit paths crossed each other.
  The ramp mouths now serve the correct carriageways. A regression
  exercises all three approach lanes against the opposing entrance at
  each end across three world configurations. Freeway routing rejects
  reverse mainline movements. Terminal arrivals converge onto the exit
  ramp, and median and exterior rails span the trimmed mainline seams at
  the lane drops. The inner corridor layout remains unchanged.
- Physical contact releases the model reservation. Settled bodies are
  eligible to rejoin a lane or their original connector once the sweep
  and actual traffic space are clear. This retains contacts, queues,
  physical vehicle identity and the player recovery penalty. The scripted
  driver checks for space behind it and can back away from a blocked
  junction. The Director uses the same existing events and controls.
- The Play Mode clearance sweep checks the physical travel envelope at
  lane stations and on supported junction movements. The parking
  chicane and reduced sidewalk speed retain dedicated tests.

### Human QA on this candidate

- At 3,300 and 5,000 targets, restart several times from the traffic menu,
  drive away from the home lane, and use Backspace beside stopped traffic.
  Verify that the car has clearance on all sides and can move under its
  own power. Approach parked vehicles and sidewalk furniture at neighborhood
  speed and confirm the approved narrowing remains passable.
- Drive the freeway each way. Observe both terminals and both signed
  reductions from cockpit and chase cameras, including cars taking the
  ramp while opposing traffic joins. Check the center rail, exterior
  rails, lane markings and visible vehicle continuity.
- Enable the Inconvenience director in F3, select the arterial route at seed 197 and
  300 NPCs, and follow the route from home. The original reproduction
  stopped on the inner through lane at the signal approximately 2.93 km
  into the commute. After contact, try reversing straight to clear the
  connector, yielding until the opposing turn clears and continuing on
  green. Try the outer through lane or a GPS detour if the lane remains
  blocked. Note whether the contacted NPC clears the junction, whether
  other traffic advances and whether Backspace is needed. Repeat in the
  backroads case at 700 NPCs. Check frame pacing on the GTX 1070 Ti.


### Remediation validation

The model and physical harness used the established 50 ms traffic and 20 ms
physics steps. Unity passed 19 Edit Mode and four Play Mode tests. The
Play Mode suite covers
six physical restarts across 3,300 and 5,000 NPC targets and three traffic seeds
(23, 197 and 812), including an occupied preferred recovery pose. The
short physical audit on world 812 used 14 blocks and reached 4,481 active
NPCs of the 5,000 target with zero pavement, elevation, proxy or visible
removal alarms. A 30-minute physical audit at 3,300 active NPCs ended with
6,559 completed trips, 494 extended trips and zero pavement, elevation,
proxy or within-fog removal alarms. The observer used the same simulation
and ramp layout and preceded the final terminal deck-edge rails.

| Scripted drive | NPC target | Director off | Director on |
| --- | ---: | --- | --- |
| Arterial | 300 | 394.2 s | 396.3 s |
| Backroads | 700 | 438.4 s | 438.0 s, one incident and one NPC recovery |
| Freeway eastbound | 700 | 998.8 s, two incidents and one NPC recovery | 1,248.8 s, one incident and one NPC recovery |
| Freeway westbound | 700 | 960.8 s, one incident and one NPC recovery | Outside the reference matrix |

The eastbound queue advanced about 46 m in the final 162 seconds of the
earlier Director-off run, while the old harness classified speeds below
0.65 m/s as a stall. The updated timeout checks forward route progress.
Both 700-NPC freeway drives took substantially longer than the original
reference drives. The corridor has a single-ramp discharge bottleneck.

The 3,300-NPC Director-enabled arterial drive stopped with zero recorded
contacts at 236 m, on lane 824 approaching the first arterial intersection.
A turning NPC was held in a connector alongside the stopped approach
queue. The scripted driver follows a fixed path and cannot change lanes
or request a detour. The rest of the city completed 13,895 movements during
the run. The exact reproduction uses seed 197, 3,300 NPCs, route 0 and the
Director enabled. Human QA should approach the first arterial intersection,
clear the connector by backing up if space allows, and try the other
through lane or a detour without contacting the queue. Local queue recovery
under that load remains open even though the reference Director cases
completed and the backroads case recovered after contact.

| Target | Active at 30 min | Completed model trips | Longest observed model stop | Tick p95 |
| --- | ---: | ---: | ---: | ---: |
| 3,000 | 2,999 | 6,817 | 482.4 s | 1.814 ms |
| 5,000 | 5,000 | 7,496 | 783.0 s | 1.938 ms |

Both 30-minute model runs recorded zero illegal transitions, position
jumps, heading deviations or model footprint overlaps. Tick times include
concurrent validation load.

The rendered comparison used the same 1280 x 720 D3D11 camera at the
west terminal, 10x requested time, 120 FPS cap and 360 simulated seconds
on the Ryzen 9 5950X and RTX 3070 Ti. The runs used the release simulation
and ramp layout and preceded the final terminal deck-edge rails.
Other validation processes were running on the PC, so the samples describe
this workload. Both audits recorded zero unsupported pavement, elevation,
proxy or visible removal alarms.

| Target | Active at end | Nearby proxies at end | Frame p95 | Peak working set |
| --- | ---: | ---: | ---: | ---: |
| 3,000 | 3,000 | 296 | 20.61 ms | 494.5 MiB |
| 5,000 | 5,000 | 408 | 23.57 ms | 491.0 MiB |


The remediated Windows x64 archive is
`Builds/BeThereInFive-Sprint1-QA-Windows-x64.zip` (39,319,180 bytes).
SHA-256 is `ccfb6e90eb0b0b2fa5d6cfcb30b89a07397a3b163eb0389bdda4cd06880fb279`.
Both smoke phases passed from a fresh extraction. The retained executable
is `Builds/Sprint1QA-Release/BeThereInFive.exe`. Local captures cover the
lane reduction at node 216 and the terminal at node 214 on this build.
The alternate world 23 westbound drive traversed the ramps and both lane
reductions at a 150 NPC target in 410.5 simulated seconds.

The release also reproduced a separate heavy contact failure. With the
Director enabled, world seed 812, 14 blocks, 3,300 NPCs and the backroads
route, the driver stopped 111 m from home after a collision with an NPC
turning through the first junction. The NPC remained physical and the
script attempted one reverse maneuver. It made no further progress for
125 simulated seconds. In human QA, try steering out of the contact or
using Backspace if the rear is occupied, and record whether the vehicle
and junction recover once the player clears the space. This remains a
merge blocker.

To reproduce the heavy scripted arterial queue on the packaged player:

```powershell
.\Tools\ValidateDrive.ps1 -Player Builds/Sprint1QA-Release/BeThereInFive.exe `
    -Route arterial -Density 3300 -Director -Headless -TimeScale 100 `
    -WorldSeed 197 -CityBlocks 13 -StallSeconds 182 -SimSeconds 1400
```

To reproduce the heavy contact case on the packaged player:

```powershell
.\Tools\ValidateDrive.ps1 -Player Builds/Sprint1QA-Release/BeThereInFive.exe `
    -Route backroads -Density 3300 -Director -Headless -TimeScale 100 `
    -WorldSeed 812 -CityBlocks 14 -StallSeconds 125 -SimSeconds 350
```
