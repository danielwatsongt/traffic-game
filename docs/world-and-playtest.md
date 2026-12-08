# World authoring and playtest

Open Assets/FirstCommute.unity in Unity 6000.6.12f1 and enter Play Mode, or run
BeThereInFive.exe from the extracted Windows build. Keep the data directory and
runtime DLLs beside the executable.

## Controls

| Action | Keyboard | Controller |
| --- | --- | --- |
| Accelerate | W or Up | Right trigger |
| Brake, then reverse near a stop | S or Down | Left trigger |
| Steer | A/D or Left/Right | Left stick |
| Handbrake | Space | South face button |
| Camera | C | Right stick click |
| Horn | H | Left stick click |

Use M for the large map, 1/2/3 for arterial/freeway/backroads, R to restart and
Escape to close the large map or quit. The GPS highlights the selected route
and calls out the next maneuver. Blue lines mark the freeways and ramps. The white
arrow shows your heading and the gold square marks work. Reach the marked work area and slow to
walking speed to record arrival. You can keep driving after the deadline or
arrival. Use F3 to select Empty, Light (1,000), Medium (3,000), or Heavy (5,000).
Heavy is the stress preset. The Seed field changes the traffic scenario. Use the Test track button for the handling pad. Backspace finds
nearby clear ground and puts the car upright. It adds 15 seconds by default.
F3 or F4 exposes the penalty, medium and heavy target populations, and how strongly
traffic concentrates on commuter corridors. Both traffic targets can be set up
to 5,000. The panel shows active population, road distribution, queued vehicles,
blocking vehicle IDs, completed journeys, and sampled pavement errors.

F2 opens live steering, drive torque, braking, tire grip, spring, damping,
suspension travel, and camera controls. The car applies the service brake while
the controls are open. Export saves vehicle-tuning.json in Unity's persistent
data directory and displays its path. The next session reads that JSON. Retain a
copy to share a setup or remove it to return to defaults. F2 also exposes
grass torque, grip and speed. Each tire blends its contact over about 0.17 s.
The default grass settings use 42% of paved torque, 53% of paved grip and a
10 m/s speed threshold. Loose-surface settings are configurable in the same
JSON for dirt or gravel colliders assigned to layer 10. The current city
uses asphalt and grass.

F3 shows the current lane, a nearby traffic decision, active population, event
history, and traffic clock controls. The GPS map colors roads by perceived
congestion. You can pause and step traffic, vary GPS lag and bias, or disable or
trigger an eligible director event.

## Authoring

Edit Assets/Resources/FirstCommuteWorld.json. The top-level version is 1. Junction
array indices are stable IDs referenced by roads and the Home and Work fields.
Positions use meters, streets are directed by From/To and OneWay, and Speed is
meters per second. Lanes is the lane count per direction. Bend sets the lateral
curve offset in meters. Junction control values are Yield (0), Stop (1), Signal
(2), and Merge (3). The Unity editor export command regenerates this file from
City.FirstCommute, so preserve hand edits before exporting the default again.

For programmatic authoring, call City.Junction, City.Road and City.Bake. The bake
derives sampled lane geometry, lane setbacks, adjacency, speed, arc lengths,
outgoing/incoming tables, and a spatial index. Engine-independent code can use
the resulting RoadNetwork without loading the scene. The Unity geometry layer
uses the same centerlines for segmented pavement, collision, and markings. Unity
generates the city when the scene starts. Expand the ground mesh and map bounds
when authoring beyond the first city's footprint.

## Rendered drive validation

Run any case against the built Windows player from the repository root.

\`\`\`powershell
./Tools/ValidateDrive.ps1 -Route arterial -Density 300 -TimeScale 1
./Tools/ValidateDrive.ps1 -Route freeway -Density 700 -TimeScale 100 -Headless
./Tools/ValidateDrive.ps1 -Route freeway -Density 300 -TimeScale 100 -SimSeconds 1800 -StallSeconds 420
./Tools/ValidateDrive.ps1 -Route backroads -Density 0 -TimeScale 25
./Tools/CompareDriveRates.ps1 -Route curb -RenderBaseline
\`\`\`

The runner follows the selected GPS route using the player car's throttle,
steering and brake with the director disabled. At 1x it uses Unity's ordinary
fixed-update loop. Above 1x it runs the same gameplay step followed by
Physics.Simulate with the same 20 ms physics step and 50 ms traffic cadence.
It schedules input by simulation step and applies bounded batches based on
the requested wall-clock rate. Headless runs skip rendering. Rendered runs
can capture checkpoints at any rate, or use -NoCaptures to skip saving images.
The comparison command reports measured speed and distance and timing deltas
against an equivalent 1x drive. The curb case drives onto grass, rejoins the
pavement and exercises the same recovery call as Backspace. Output goes to
a per-case log under Logs and a capped set of frames under Builds/DriveValidation.
The frames use the live camera and the game's route-map renderer. Use
`-SimSeconds` and `-StallSeconds` to distinguish a delayed arrival from a car
that remains stationary. Use a human
drive at normal speed to assess controls, camera feel, UI interaction and pacing.

## NPC endurance and profiling

NPC audits use the live city and the fixed-step physics pump with the director
disabled. The player car is inactive and the camera overlooks the specified
junction. Each modeled vehicle is sampled against the welded pavement collider
once per second. Output reports unsupported poses, pavement elevation error,
proxy position error above 5 m, physical incidents, queue reasons, completed
journeys, frame timing and memory. Rendered audits save up to five frames in the same case folder.

```powershell
./Tools/ValidateDrive.ps1 -Route audit -Density 300 -TimeScale 100 -Headless
./Tools/ValidateDrive.ps1 -Route audit -Density 700 -TimeScale 100 -Headless
./Tools/ValidateDrive.ps1 -Route audit -Density 1000 -AuditNode 36 -AuditSeconds 30 -TimeScale 1
./Tools/ValidateDrive.ps1 -Route audit -Density 2500 -AuditNode 40 -AuditSeconds 30 -TimeScale 1
./Tools/ValidateDrive.ps1 -Route audit -Density 5000 -AuditNode 16 -AuditSeconds 360 -TimeScale 10
./Tools/ValidateDrive.ps1 -Route audit -Density 700 -AuditNode 37 -AuditSeconds 10 -TimeScale 25 -UnderDeck
dotnet run --project Tools/TrafficBench -c Release -- --endurance
```

The headless .NET fixture separately measures 30 simulated minutes per target
at 300, 700, 1,000, 2,500 and 5,000 cars. It checks lane transitions and position
continuity at each traffic tick and tests model vehicle footprints for consecutive
overlap and large departures between heading and movement direction. It reports actual population, stop duration and throughput alongside tick
time and process memory. Use the Unity audit for collider and incident observations.

## Human validation

1. Compare keyboard and controller on the proving ground. Check small steering
   corrections, weight settling after abrupt braking, handbrake recovery, a hill
   start, and accelerating out of a turn. Tune live, export, restart and verify
   the settings reload.
2. On empty roads, weave within and across lane lines, reverse, make a U-turn,
   mount a low curb and compare asphalt and grass. Try both cameras in a tight
   gap and at freeway speed. Record what felt predictable and what needs tuning.
3. Repeat the commute via freeway, surface streets, and backroads with the same
   normal seed. Record route, elapsed time, longest delay, and whether the GPS
   reroutes after ignoring a turn. Repeat with heavy traffic and the director off.
4. Straddle a lane line in traffic and watch both queues. Try a wrong-way
   encounter and low-speed side contact. Check that nearby NPCs brake or change
   lane and that collision handoffs and recovery look continuous from both
   cameras. Inspect blocked junction and recovery behavior in diagnostics.
5. Force an eligible director event, compare against a director-off run, and
   check signals maintain clearance. Verify arrival, late arrival, repeated
   restarts, and free exploration after the deadline.

Automated tests cover parts of these scenarios. A human still needs to judge
handling feel, camera comfort, collision appearance, and full-route playability.


## Sprint 2 regional world

Play Mode and the Windows player default to the 6 km square regional city. The
commute starts in a West Mesa cul-de-sac and ends downtown. The timer allows
15 minutes. The arterial route uses a surface connection from West Mesa around
the D1 terminal signals. The freeway option includes the stack transfer, and
the backroads route crosses the ravine on the lower collector connection.

`-commute-world-seed` varies neighborhood details and terrain detail. It keeps
the district locations, the commute anchors, and both freeway corridors fixed.
Use the following commands to inspect or drive the regional layout.

```powershell
dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --layout-audit
dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --endurance 1000 3000 5000
./Tools/ValidateRegionalMovements.ps1
```

See the [Sprint 2 execution record](sprint-2/plan.md) for movement coverage,
traffic audit results, and remaining QA.

## Sprint 1 city settings

Launch the Windows player with `-commute-sprint-1` to load the deterministic
`City.BuildingTheCity` fixture. Use `-commute-sprint-0` for the authored JSON
fixture. The block-count setting below applies to Sprint 1.

| Windows player option | Default | Effect |
| --- | ---: | --- |
| `-commute-world-seed` | 197 | Changes neighborhood road offsets, bends, and roadside dressing. |
| `-commute-city-blocks` | 13 | Sets the number of blocks per axis, from 10 to 15. |
| `-commute-frontage-density` | 1 | Adjusts the spacing of street furniture and frontage, from 0.25 to 1.5. |

Home, work, and the freeway corridor stay fixed. F3/F4 shows the world seed,
road mileage, junction and district counts, and directed reachability. The
existing Seed field controls traffic scenarios. The world options apply at
startup. The asphalt, grass, and sidewalk surfaces have separate contact
tuning. Sidewalk speed, torque and grip are available in the handling JSON
as `SidewalkSpeed`, `SidewalkTorque` and `SidewalkGrip`.

```powershell
dotnet run --project Tools/TrafficBench -c Release -- --world-only --seed 23 --blocks 11
dotnet run --project Tools/TrafficBench -c Release -- --endurance 700 3000 5000
./Tools/ValidateDrive.ps1 -Sprint1 -Route freeway -Density 700 -TimeScale 100 -Reverse -Headless
./Tools/ValidateDrive.ps1 -Sprint1 -Route audit -Density 3000 -AuditNode 214 -AuditSeconds 10 -TimeScale 1
```

A return freeway drive exercises the other terminal entrance and exit. Audit
node IDs refer to the baked layout and vary with the block count. Typical
inspection points on the default layout are 2 (residential), 106 (commercial),
137 (downtown), and 214 (east freeway). Use F3 with the director disabled to
assess ordinary queues, then repeat with its existing events enabled. At the
highest load, compare the active population and completed journeys along with
frame timing and unsupported pavement counts.
