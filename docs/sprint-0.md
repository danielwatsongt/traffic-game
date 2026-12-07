# Sprint 0 â€” The First Commute

Approved December 7, 2026. Epic #1, child issues #2â€“#11, Project #4.
Work on epic/1-first-commute and deliver a single ready-for-review PR with
Closes #1 and references to the completed children. Do not merge.

## Approved plan

1. Pin Unity 6000.6.12f1, URP, Input System and text serialization. Separate pure
   simulation, gameplay, presentation, editor and test code. Verify reset and build.
2. Develop a free-driving Rigidbody commuter car on a dedicated proving ground.
   Tune wheel grip, braking, steering, suspension, weight transfer and cameras.
   Support keyboard/controller, reverse, handbrake, collision and engine/brake/horn audio.
   Provide a live developer panel with exportable handling and camera settings.
3. Build a versioned directed road/lane graph with curved and elevated geometry,
   intersections and lane connectors, spatial occupancy queries and A*. Generate
   driveable city geometry, markings and simple modular scenery from the same data.
4. Implement seeded fixed-tick microscopic traffic with IDM following, MOBIL-style
   gap and lane decisions, safe spawn and recovery, and headless replay. Add signals,
   stops, yields, conflict control and queue recovery. Observe the physical player
   footprint across multiple lanes and levels. Preserve position, rotation and
   velocity during NPC physics handoffs and blend safe recovery without snapping.
5. Add route alternatives, delayed/noisy observed traffic, ETA and rerouting.
   Add bounded seeded director events through normal traffic and signal controls.
6. Deliver one seamless home-to-work city at 1 unit/m, targeting 4 Ã— 4 km,
   4â€“6 km freeway, 20â€“30 km surface streets and three meaningful routes.
   Aim for 3â€“5 minutes empty, 5â€“8 normal, 8â€“12 heavy. Preserve free exploration,
   start/deadline/arrival/results, restart and scenario seed. Prioritize driving,
   simulation correctness, layout and gameplay over decorative fidelity.
7. Verify clean checkout, editor/runtime reset, automated graph, replay, traffic and
   commute tests, diagnostic views and 100/500/1000-NPC headless benchmarks. Profile
   Windows standalone performance and package a playable ZIP with controls, world
   authoring documentation and validation results. Record human feel review separately.

## Progress

- Planning complete. Retrieved all tickets and confirmed no comments or native
  dependency records. Added and verified all 10 native child relationships.
  Epic and all children are already on Project #4.
- Unity 6000.6.12f1 and .NET 8/10 SDKs detected locally.
- Created the epic branch and committed the approved plan.
- Implemented the Unity project, vehicle and live tuning, pure road and traffic
  model, world definition and bake, GPS, director, and commute lifecycle.
- Added bridge handoffs that retain the body's pose and measured linear and
  angular motion. Recovery blends the settled body back toward an available
  lane. NPCs that cannot rejoin remain physical until well out of view.
- Added batch validation, a deterministic headless fixture and a standalone
  driving/restart smoke test. Human playtesting has not been performed.
- Clean checkout validation started from d0f2074, the gameplay source commit.

## Implementation decisions and remaining checks

- One commuter car uses WheelColliders, a compound physical body, keyboard and
  gamepad input, and two camera modes. F2 exposes tuning and exports JSON to
  the persistent data path. Simple procedural geometry and synthesized sound
  support the first commute.
- Surface intersection admission uses conservative one-vehicle reservations,
  waiting-time priority, and downstream capacity checks. Protected left windows
  and permissive gap rules share that reservation. This limits throughput
  compared with allowing simultaneous nonconflicting movements.
- Traffic recovery blends poses only when the car is slow, upright, close to
  the lane, heading in its direction, and has clearance. Real-time collision
  appearance and recovery feel need the human drive checklist.
- The world definition stays in source control. City generation and routing
  build from it in the player. The map has 41 junctions, 139 directed lanes,
  4.87 km of freeway and 30.25 km of nominal surface centerline. Commute timing
  targets need full manual runs on all three corridors.
- Replay verification uses seeded headless scenarios and scripted observations.
  Live-run capture and replay of Unity physics is outside this implementation.
  The short rendered launch smoke test is separate from full-city profiling.

## Automated evidence

Clean import of d0f2074 passed six Unity Edit Mode tests and one Play Mode
test. Coverage includes route connectivity, seeded traffic repeatability,
footprint braking, intersection unblock, world serialization, the commute
clock, and scene start, physical throttle response, and restart.

The Release headless runner used .NET 8 on a Ryzen 9 5950X. Seed 197, 900 warm-up
ticks and 1,200 measured ticks per case at a simulated 20 Hz. The obstruction
case blocks a surface lane for the first 900 measured ticks. All cases reached
their target population and briefly ran one vehicle below target.

| Target NPCs | Scenario | p50 ms | p95 ms | p99 ms | Managed bytes/tick | Replay hash |
| ---: | --- | ---: | ---: | ---: | ---: | --- |
| 100 | Steady | 0.03 | 0.03 | 0.05 | 45 | dea7b9d0 |
| 100 | Obstruction | 0.03 | 0.03 | 0.04 | 69 | dea7b9d0 |
| 500 | Steady | 0.12 | 0.13 | 0.15 | 110 | 9b9c535b |
| 500 | Obstruction | 0.12 | 0.14 | 0.15 | 139 | f521e31e |
| 1,000 | Steady | 0.12 | 0.13 | 0.17 | 129 | 438ef2b6 |
| 1,000 | Obstruction | 0.12 | 0.13 | 0.14 | 158 | 278af213 |

Run the fixtures with dotnet run --project Tools/TrafficBench -c Release.
The 100-car fixture had no car reach the designated obstruction during the
measurement, so its two hashes match. The footprint braking test supplies a
direct low-population check of obstacle behavior.

The clean-checkout and working-tree benchmark runs produced identical hashes
for all six cases. Unity built the Windows x64 player from the same gameplay
source commit. The headless smoke run and an extracted-ZIP run at 1920 x 1080
on the RTX 3070 Ti both passed. The script drove 11.3 m on the proving ground
and reloaded into a commute with 300 NPCs and active GPS lane matching. This
short smoke run does not measure full-route frame pacing.

Deliverable in the shared workspace: Builds/FirstCommute-Windows-x64.zip
(39,267,233 bytes). SHA-256: a0532b58f77325c5277441b92ec2e58b085f42d129e3103aa728c8ae1655b608.

Human verification remains for handling, camera comfort, collision continuity,
and commute timings and pacing across all three corridors. See the
[playtest guide](world-and-playtest.md).

## Human playtest follow-up

The first human playtest rejected Sprint 0. Keep the existing epic branch and
PR #12 open. Acceptance now requires integrated driving evidence and a new
human drive after the revisions.

- Map rendering moved from rotated IMGUI lane fragments to a clipped map
  texture made from continuous road centerlines. Map matching, road classes,
  signed maneuver guidance and the three route policies share the baked
  network. Freeway routing explicitly plans access, a substantial freeway
  section and exit instead of assuming freeway-biased costs will pick I-5.
- Street ribbons now end at the same lane mouths used by the traffic graph.
  Shared junctions, graded shoulders, setback markings and beveled sidewalks
  form a welded pavement collider. Junction trajectories are sampled along
  the shared surface. Corridor frontage, roadside signs and overhead
  infrastructure render from the generated world.
- Player stability, traction and clearance were revised. Backspace searches
  nearby ground for an upright clear placement and charges the configurable
  commute penalty. Vehicle tuning and JSON export are retained.
- Traffic reserves lane-change gaps in both lanes, samples arc-length movement
  trajectories, and uses conflict checks for concurrent junction admissions.
  Admission checks the leading car. Physical footprints block only the relevant
  path, so a player waiting near an intersection cannot hold all traffic.
  Road-facing collision proxy handoffs retain physical pose and momentum.
- The demand model weights residential-to-employment commutes and freeway
  through trips. Diagnostics retain the scenario and director switches and
  expose target population, corridor concentration and movement throughput.
- The standalone validation runner uses real throttle, steering, braking,
  wheel contact and traffic. Capture output is capped per case in
  Builds/DriveValidation. Build and test logs go under Logs.

### Accelerated physical validation

The Windows player has one gameplay step shared by Unity's ordinary fixed
update and the manual validation pump. The pump issues the scripted input,
vehicle and traffic updates, and PhysX simulation at every 20 ms step.
Traffic advances in 50 ms ticks using a simulation-time accumulator. The
pump batches work against a wall-clock budget and reports achieved rate.
It skips rendering in headless runs. Optional captures render the live
driving camera and composite the same bounded navigation map at a checkpoint.

\`Tools/CompareDriveRates.ps1 -Route curb -RenderBaseline\` ran a 1x rendered
comparison and four headless accelerated cases on the Ryzen 9 5950X and RTX
3070 Ti reference PC. All five runs traveled 195.1 m in 34.9 simulated
seconds and 1,748 fixed steps. The car spent 6.8 simulated seconds on grass,
rejoined pavement, and applied the 15-second recovery penalty.

| Requested | Achieved | Wall seconds |
| ---: | ---: | ---: |
| 1x | 0.98x | 35.47 |
| 10x | 9.97x | 3.50 |
| 25x | 24.88x | 1.40 |
| 50x | 49.63x | 0.70 |
| 100x | 98.71x | 0.35 |

These rates measure the drive after city startup. The matching curb results
verify this scenario. Full traffic throughput is lower, and Unity physics
can vary between runs. Use 1x rendered runs for camera and frame pacing.

### Updated automated verification

- 10 Edit Mode tests and 2 Play Mode tests passed with Unity 6000.6.12f1.
  The fixture started 32 vehicles on four approaches with opposing, crossing
  and turning movements. Every occupied signal cycle made progress and all
  32 cleared without conflicting movements or longitudinal overlap. The
  director was disabled. A separate test checks occupied and clear incident
  re-entry near a destination junction.
- The Play Mode road audit casts against the generated game colliders along
  lane samples and through non-U-turn connections. It checks pavement
  support, terrain clearance and static obstacles in the vehicle envelope.
- The updated map contains 44 junctions and 145 lanes, with 4.87 km of freeway
  and 30.91 km of surface road centerline including access ramps and the short
  commercial side streets. The eastern exit and shared road grade were revised
  after physical drives and frame review exposed problems.
- Two successive headless runs matched all six replay hashes. Steady and
  obstructed p95 values in milliseconds were 0.05 and 0.05 at 100 NPCs,
  0.24 and 0.06 at 500, and 0.14 and 0.14 at 1,000. These are pure simulation
  timings, separate from player physics and graphics performance.

### Integrated driving on the updated build

| GPS route | NPC target | Result | Physical distance | Simulated time |
| --- | ---: | --- | ---: | ---: |
| Arterial, rendered | 300 | Arrived | 3.53 km | 305.1 s |
| Freeway, rendered | 0 | Arrived | 6.73 km | 391.2 s |
| Backroads, headless | 700 | Arrived | 5.25 km | 546.0 s |
| Freeway, rendered | 300 | Blocked after collision | 3.98 km | 565.0 s |
| Freeway, headless | 700 | Blocked near merge | 2.08 km | 530.6 s |

The physical drives used steering, throttle and brake with the director
disabled. A previous 300-NPC freeway build completed with one incident and
one recovery. Busy freeway incidents and local queues remain open on the
current build. The harness does not plan overtakes around a wreck. The
700-NPC backroads run achieved 25.75x during concurrent validation. The empty
rendered freeway drive achieved 45.25x.

Reviewed rendered residential streets, junctions, freeway access and travel,
a three-frame queue sequence, the employment district, both camera views
and both map sizes. Captures use the live camera and production map backing
texture. Human checks remain for GPS-only navigation, controls, camera feel
and traffic pacing.
