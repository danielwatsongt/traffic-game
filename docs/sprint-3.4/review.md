# Sprint 3.4 · Windows review guide

[As-built map](built.png) · [Compare all three maps](compare.html) · [Approved plan](plan.md) · [Execution record](execution.md) ? [Test results](evidence.md)

Open compare.html from disk beside the three PNGs. Switch between Existing, Proposed and As built. Select a route to trace the seed-197 zero-traffic plan. Line thickness and the passing loop are exaggerated. The as-built survey uses the fitted rail paths and station centers. All 307 original street centerlines matched the approved base point for point. One change to the freeway shoulder at the southwest stack landing clears the outside lane where the descending ramp previously overlapped it.

## Explore

Launch Builds/Sprint34-Review/BeThereInFive.exe. Default window is 2564 × 990. Use F9 to check the Director is disabled for natural service checks. Use F3 to choose population or restart. R restarts outside the tuning and debug panels. Backspace requests recovery to a verified road location and incurs the ordinary penalty.

| Try this | What to watch |
|---|---|
| Follow the freeway via D1 and D4 | See the Creekside cut overhead. There are no railway gates on either freeway. Check merges and stacked elevations. |
| Take the arterial through freight | Watch H2 close across six lanes. Check the tail clears and the queue starts moving. L1 is shorter and more frequent. |
| Drive Backroads | Try a pass on the Creekside descent, cross H3, then follow the guardrailed Narrows to the two Midtown crossings. Compare passing room with WestFarm. |
| Explore residential blocks and downtown | Mount curbs, try gaps, reverse out of a driveway and try cutting across a corner. Look for props obstructing legal turns. |
| Explore the rural edges | Try the farm entrance and dirt beyond it. Cross the drainage swale by EastValley. Check that the neighboring fields allow reentry. |
| Enter at L3, heading north | Follow the slab past Bench Rise. The parapets above B leave no continuous shoulder. Exit at L4 or continue to L5 near Work. An approaching tram does not wait for you. |
| Enter at H3, heading north | Follow the ballast beneath the road decks and over B and the creek. Try escaping before the abutment. The last road crossing is behind you. |
| Check the navigator | Pass on the wrong side in both directions and return. Compare the route revision, next turn, trip left and ETA with a genuine missed turn or reversal. On tracks, check estimated road access and the legal onward route. A dashed line marks the approximate leg. |

## F10 · rail diagnostics

The first three lines of the panel describe the service clock, block owners and dispatch. Both lines run without the panel. Manual requests use the same reservations as the timetable. Visiting a site never requests a train.

* Click H1–H3 or L1–L5 to visit clear track just north of a gate. The three span buttons place the car on a bridge approach facing the indicated direction. These are explicit debug placements. If unavailable, wait for moving traffic to clear.
* Press either direction for freight or tram to request the next safe departure. Hold F11 while F10 is open to advance the world at up to 6×. Release before driving. A freight train requested against an occupied line waits for the opposing tail to leave. A tram already in motion must finish its trip before it can depart again.
* Each gate row shows its phase or wait for committed traffic, an approximate interval, queue size, oldest stopped time and train ID. Scroll for the six most recent opening and warning events. Test requests while another service runs and compare queue release times.
* The 6.24 km freight route uses 320–600 m trains and a requested interval of 420 s with seeded variation. The 3.34 km light line uses two 32 m sets, a target of 340 s per direction and 12 s station dwell. These are requested settings. Clearances, berths and actual travel constrain the timetable.
* Change minimum and maximum freight length, freight interval, light headway and dwell in F10. Edits apply at subsequent dispatch or dwell decisions. Restart resets requests, settings and schedules. Reproduce with the same seed, initial population, starting conditions and command ticks.

The light line has a passing loop at Midtown Market. South Gardens and Work Square are turnback terminals. The exclusive northern section runs through Bench Rise and across the bridge. Watch the two sets exchange blocks at the loop. The northbound and southbound berths are offset physically. There is no passenger boarding or detailed signaling.

## Report an issue

Include the build directory, world and traffic seeds, density, route preference, Director state, tick, gate or junction, and any debug timing changes. For a stalled queue include the oldest wait, the head vehicle's stop reason and whether the receiving road is clear. For recovery failures include the initial impact angle and which directions were blocked.

The PR remains open for owner QA and explicit merge approval.

## Rammed traffic

Glance a moving car at an angle, stop across its escape path, then reverse away. The struck car stays a physical body. Once settled it can steer out with forward and reverse arcs, braking between gears. A fresh impact interrupts that maneuver. A car hemmed in by traffic can remain stuck. Backspace still applies to the player's own recovery.

The maneuver search is local and bounded. It retries near the player, checks the ground and occupied space, and requires a correctly aligned handoff within 10 cm and 3°. It may leave a distant, overturned, badly displaced or blocked vehicle where it came to rest. NPCs use a rolling rigid-body model for these maneuvers. They do not simulate individual powered wheels or vehicle damage.
