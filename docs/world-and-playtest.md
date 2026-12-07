# World authoring and playtest

Open Assets/FirstCommute.unity in Unity 6000.6.12f1 and enter Play Mode, or run
FirstCommute.exe from the extracted Windows build. Keep the data directory and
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
and calls out the next maneuver. Blue lines mark I-5 and its ramps. The white
arrow shows your heading and the gold square marks work. Reach the marked work area and slow to
walking speed to record arrival. You can keep driving after the deadline or
arrival. For a different seed or empty/normal/heavy demand, open F3 and select a
scenario. Use the Test track button for the handling pad. Backspace finds
nearby clear ground and puts the car upright. It adds 15 seconds by default.
F3 exposes the penalty, normal and heavy target populations, and how strongly
traffic concentrates on commuter corridors.

F2 opens live steering, drive torque, braking, tire grip, spring, damping,
suspension travel, and camera controls. The car applies the service brake while
the controls are open. Export saves vehicle-tuning.json in Unity's persistent
data directory and displays its path. The next session reads that JSON. Retain a
copy to share a setup or remove it to return to defaults.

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
The frames use the live camera and the game's route-map renderer. Use a human
drive at normal speed to assess controls, camera feel, UI interaction and pacing.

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

