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

Use M for the large map, 1/2/3 for fastest/freeway/backroads, R to restart and
Escape to close the large map or quit. Reach the marked work area and slow to
walking speed to record arrival. You can keep driving after the deadline or
arrival. For a different seed or empty/normal/heavy demand, open F3 and select a
scenario. Use the Test track button for the handling pad.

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

