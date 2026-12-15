# The Infrastructure Bill · Sprint 3.4

**Approved · execution authorized · 15 December 2026**  
[Epic #83](https://github.com/danielwatsongt/traffic-game/issues/83) · [Compare the maps and trace each commute](compare.html) · [Existing](existing.png) · [Proposed](proposed.png) · [Session record](execution.md)

## The decision

Keep the grid, grades, ramp movements and commute endpoints. Give the city two distinct rail journeys. Long freight follows low ground from the industrial district through the ravine and out over the creek. A short electric line climbs from the South neighborhoods through Midtown to a terminus one block from Work. Protect the freeway from gates. Make the most tempting shortcut the smooth light-rail deck above Freeway B. A player can see downtown straight ahead from the approach, but once on the deck they have to share it with the trains.

Approve the corridors, street treatments, service pattern and delivery gates below. Exact curve radii, vertical profiles, setbacks, occupied bays and timings remain subject to measured clearance and playtests. Local shifts within the same blocks are expected. Return for review if a route, interchange, principal crossing, terminus or major architectural contract must change. No new road links, deleted turns, freeway realignments or long bored tunnels proposed.

![Proposed city](proposed.png)

### How to read the survey

Both plates use the same 6 km square, north up, local metres X east and Z north. Shading uses natural terrain, not finished deck elevations. The interactive view traces the current plans on both plates. Symbols and treatment widths are enlarged. Open hatching marks examples, not the only drivable land. Red and teal are proposed rail centerlines. The small crosses are road-level gates, yellow spans are selected structural work. Colored street strokes mark candidate stretches, not continuous walls.

I ran the current regional factory and bake from main 5964755, seed 197, default frontage, in an external .NET survey. The plots use all 307 Street.Center polylines, land use and relief on a 15 m grid, RegionalTerrain creek and ravine, Home and Work. The graph has 238 nodes and 782 directed lanes. Following TrafficBench --sprint-2 --world-only, I used zero traffic, the first Home lane and the three Navigation plans. The lane sums below exclude the common starting lane and junction connectors, as in the bench. The overlays include the start. These are snapshots, not predictions of live choices.

| Current choice | Lane sum | Proposed encounter and decision |
|---|---:|---|
| Freeway | 5.69 km | Take D1 to A, stay through cloverleaf and stack, leave at D4. No train gate. The Creekside underpass and tighter last block reduce shoulder escapes. Keep every merge, weave and distributor. |
| Arterial | 6.52 km | Descend Mesa, meet H2 on the freight trunk, then L1 toward South Valley. A closing H2 makes the earlier FreightWest turn toward RavineWest worth considering. H3 may be next, so evaluate arrival times before suggesting it. |
| Backroads | 7.31 km | Climb via Creekside, descend the cut, cross H3 before the narrow ravine deck, then L2 and L3 toward Bench West. The D3 crossing of the ravine is the alternate to test upstream. From L3 a reckless driver can take the tracks up to L4. |

## Rail alignment for approval

Survey intersections below are rounded interpolations along the existing road centerlines. Y is the approximate road height, not a rail construction elevation. Each gate spans both directions and all applicable lanes. No gated freeway or ramp, no at-grade rail junction.

| ID | X, Z · road Y (m) | Street and treatment |
|---|---|---|
| H1 | −600, −2036 · 29 | Industrial rear street (94). Flush yard access, gaps in the fence, trucks queue clear of the next block. |
| H2 | −600, −1805 · 30 | FreightWest–FreightEast (18). Full arterial gates, long approach warnings, keep turn storage clear. Rough shortcut from H1 to H2. |
| H3 | −475, −1141 · 30 | RavineWest–RavineEast (11), rural approach about 247 m from the west node. Short raised crossing pad before the bridge. Last public road access to the northern freight run. |
| L1 | 885, −1260 · 30 | RavineEast–SouthValley (20). Cross the trunk between junctions. Maintain median refuge only outside the train envelope. |
| L2 | 1186, −615 · 32 | MidtownNorth–MidtownEast (14). Short block near shops. Protect the upstream turn and keep curb access beyond the warning equipment. |
| L3 | 1349, −453 · 34 | BenchApproach–MidtownEast (32). Raised flush pad, accessible start of the downtown shortcut. |
| L4 | 1750, 851 · 51 | West approach to BenchCenter (80). Deck returns to grade. A driver can peel off onto the arterial. |
| L5 | 1750, 997 · 52 | Downtown local (86). Low-speed crossing before terminus. Keep the station and stopped train entirely clear. |

### #64 · Freight through the valley

About 6.25 km inside the map. Control points in X,Z metres, south to north. Smooth the bends and re-intersect the baked lanes before construction.

    (−600,−3000) → (−600,−1750) → (−480,−1150) → (−65,−420)
    → (0,−100) → (−40,200) → (−460,1050) → (−600,1600) → (−600,3000)

Use the ravine floor below the D3 arterial near (−34,−265), then below A near (−11,−12). Road heights are about 41 and 33 m over natural ground around 24 m. Target track near 23–24 m below A, check actual soffits, lateral supports and the entire vehicle envelope before locking grade. Climb gradually to about 33–34 m to span B near (−428,986), road about 24 m. Carry the track over the creek near (−490,1167), valley floor 18 m. Land on the north bank with a visible maintenance turnout onto open ground. No invented road connection. Keep support columns out of travel and recovery space.

Use a single through track with conflict-free dispatch beyond both boundaries. Extend the simulation beyond sight distance plus the longest consist and stopping margin. Alternate directions only after tail clearance, allow spaced same-direction followers. No on-map spawning, reversal or disappearance. Start tuning around 320–600 m freight, 16–21 m/s, one passage every 6–9 simulated minutes, with bounded seeded variation. Expect roughly 15–38 seconds of train body at a point plus warning, crossing width and release. Hold following departures off-map if required. Include occasional close pairs and a maximum continuous closure budget enforced at dispatch. Freight only this sprint.

### #85 · South Gardens to Work Square

About 3.29 km. Predominantly single track with a passing loop at Midtown Market. The L3–L4 elevated shortcut is a single track between solid parapets with no continuous escape shoulder. Follow the west edge of South housing, cut through the market district, then climb alongside the arterial system and cross B on a separate deck near (1626,285), road about 31 m. Target rail about 43–45 m there. Finish in a paved urban transit strip with street-level crossings. Avoid sharing an NPC travel lane. Preserve the shopping and airfield reserves.

    (820,−1930) → (820,−1550) → (885,−1260) → (910,−950)
    → (1235,−555) → (1520,−300) → (1600,190) → (1750,730) → (1750,1080)

| Stop | Approximate center | Reason |
|---|---|---|
| 1 South Gardens | 820, −1930 | Residential terminus, short path from the South loop. Keep the neighborhood streets intact. |
| 2 Midtown Market | 910, −950 | Shops and jobs just north of L1. Give the platform a straight tangent away from the bend. |
| 3 Bench Rise | 1558, −65 | Foot of the elevated approach. Provide a paved escape apron before the bridge parapets. |
| 4 Work Square | 1750, 1080 | Downtown arrival about 140 m from Work, south of the shops road. Preserve the Work approach and sight triangle. |

Use short bidirectional sets around 28–40 m, up to 14–18 m/s between stops, lower through downtown. Start with 10–18 s configurable intermediate dwell and an initial requested headway of 340 s per direction, subject to block availability. Two sets reverse while stopped at terminals. Reserve the whole single-track section through the next safe berth, retain it to tail clearance and arbitrate opposing moves deterministically. Keep terminal occupancy and the two separate loop berths protected. Never let a dwelling train hold L5. Warn from the actual approach after departure. Coordinate L2/L3 and L4/L5 as nearby groups with separate clear times. Allow a future branch at Midtown through data and platform spacing only. No second line.

### #86 · What a driver can get away with

* All eight crossings use flush panels. The gate arm blocks the marked approach when down. Leave plausible space around the end where the verge permits. No player stop rule. Use real gate motion and collision with a yielding hinge or obstruction response that cannot crush or launch the car.
* H1–H2–H3 is rough, slower and reachable in both directions. Beyond H3 the freight line runs under roads and onto the creek span. A turnout before the climb and another beyond the north abutment allow escape. On the narrow deck an oncoming train is a genuine hazard. No forced return or special immunity.
* L3–L4 is the smooth shortcut past the Bench approach. L4–L5 continues into tight downtown blocks. Use low embedded rail heads, raised platform edges, railings only at drops and real station openings. Keep ground-level access beside South Gardens. Provide off-track space before constrained stretches, not a continuous escape lane.
* Trains use linked, swept solid car bodies following distance along curves, with protected coupling gaps. Check side impacts, nose-on impacts and a stationary car. Keep train motion authoritative. Prevent tunneling, player entrapment in seams and explosive impulses. Preserve voluntary road recovery at a clear, supported, correctly oriented location outside approaching sweeps.

## Street works

Street numbers are zero-based survey indices for this seed and revision. Author by named endpoints, block and distance along the road. Verify identity against the bake instead of assuming array order remains stable.

| Ticket | Sites and construction | Evidence required before acceptance |
|---|---|---|
| #69 | Home–MesaLoop–MesaGate and West loop (0,1,87,88), Creekside (90,91), South (49,50,53,54), downtown (64,99). Stagger short occupied sections and empty curb gaps. Use existing parking strips where possible, recessed bays outside pavement elsewhere. Align driveway cars to actual house pads, keep the apron usable. | Stable seeded occupancy, paint and orientation. No overlaps with spawn, movement sweeps, driveways, hydrants, junction visibility, existing chicanes or adjacent buildings. Hit a parked car, pass through a real gap and verify active NPC counts unchanged. |
| #70 | RidgeGate–RidgeTurn–RidgeOverlook (16,17) climbs from about 27 to 117 m. Treat the lower suspended bends as supported ledges with outside rails. Shape the upper ridge into an uphill rock cut with a steep downhill face. Add a second cut on CreeksideShops–RavineWest (10) downhill of A, around (−880,−975). | Both directions, crest and shoulder transitions, constrained passing behind a slow car, exposed downhill edge, no collider seams or unsupported road. Keep the overlook a dead end. |
| #71 | WestFarm–RidgeGate (15) at (−2510,609), deck about 28 m over creek floor 18. Narrows on (11) at (−183,−1178), deck 30 over 22. Add solid parapets and continuous shells. Keep Freeway A open below Creekside near (−983,−885), upper deck roughly 56 over A at 29. Constrain with abutments and rock shoulders outside freeway clearances. Use short open underpasses at the freight crossings. | Sweep both directions at all levels, include shoulders and tall NPCs. Test a stalled vehicle on Narrows, an opposing-lane pass when clear and a legal detour via D3 before commitment. Verify the queue drains after release. No fill under the upper decks or unnecessary tunnel excavation. |
| #72 | BenchCenter–Work (69,70), shops east of Work (57,58), inner grid (73–76,83,84). Set solid storefronts back at junctions, alternate walls and planters with real loading entries. Leave the eastern edge and selected side streets roomier. | Drive at the facade and try the sidewalk around a queue. Preserve visible doors, sight lines, traversable curbs, pedestrian space for later #63, station access, all turns and finish detection. |
| #73 | West farm approach (149) gets a field fence with working gaps. EastValley–Foothills (35) gets drainage, trees and sloped shoulders. Leave the shared Pasture approach alone. Retain open fields west of WestFarm, north of the creek and southeast of South. | Seeded terrain agrees with wheel contact. Drive into and out of a shallow ditch, use a farm entrance and cross an open field back to a road. No trap, hidden collision sheet or obstruction to future #62. |

### Owner amendments at approval

Expose freight lengths and service intervals, light dwell and headway as tuning settings. Provide debug-only status and manual dispatch via the same safe scheduler. Natural and requested trains are independent of player location. Test contention, both loop berths, repeated requests, restart and starvation.

## Implementation sequence

### G0 · Freeze the baseline and contracts

Create one epic feature branch from the verified base after approval. Record the approved revision, ticket checklist, ownership, fixtures and checkpoints here and in the execution record. Recheck upstream changes first. As supervisor I will assign implementation to workers, coordinate reviews and integrate in dependency order. Workers share the branch with exclusive file ownership. Use up to three parallel workers, rotating reviewers in as work lands. Serialize Unity import, EditMode, player builds and performance runs. Isolate concurrent .NET outputs. No worker publishes changes independently.

1. Reproduce main on the same hardware. Capture topology and regional trips, lane IDs, widths, lane-change windows, legal connectors, chicanes, deck heights, freeway audit, terrain seams, route probes, seeded replay and Windows controls. Include legacy factories and empty infrastructure. Identify the longest stopped vehicles before adding rail.
2. **World worker** owns RegionalLayout, City.Bake, RegionalTerrain, RoadNetwork and the immutable infrastructure data. Keep the current City.FreewayRevolution → FitRoad → Bake order, bind named spans and physical envelopes to final pavement, DeckPoint cross-grade, junction edges, lane stations and connector sweeps. Publish stable IDs, surface and obstruction queries, road access openings and separate rail geometry. Preserve trip IDs and road-only routing. Do not reconstruct the regional world from the simpler WorldDefinition snapshot. Keep a no-infrastructure path for older worlds and matched controls.
3. **Simulation worker** owns the rail clock, ordered paths, movement profiles, services, consist extents, dwell, stop zones, approach windows and occupancy snapshots. **Navigation worker** owns pose, route anchor and immutable delay contracts. Agree units (metres, seconds, integer simulation ticks), coordinate transforms, deterministic ordering, independent seed streams and reset behavior before splitting features. Shared files have one writer. An independent reviewer checks vertical envelopes, simulation boundaries and compatibility before broad integration.

### G1 · Parallel construction

* World worker lands #71 structural envelopes and #70 cuts first. CityGeometry currently uses street-wide Structure/Elevated flags and visual deck undersides. Apply treatments by span. Match top, underside, fascia, rail joints, retaining faces and support colliders. Remove covered terrain triangles and stitch local high-resolution patches to the coarse terrain instead of laying ditches over a solid surface. Regenerate collision and visuals from the same profiles. Verify swept clearance of every crossing and no unplanned track/road overlap.
* Frontage worker takes exclusive ownership of CityGeometry integration once the span interface is fixed. Split out placement modules for #69, #72, #73. The existing HasParking hash changes HalfPavement and chicanes change trajectories. Preserve both. Replace opportunistic placement on selected blocks with a stable reservation pass. Exclude travel, rail, stations, bridge ends, signs and sight triangles, then place buildings, doors, driveways, hydrants, trees, furniture and stationary cars in that order. Use spatial bins, batched visuals and simple solid colliders. Do not create NPC drivers for parked cars. Keep placement deterministic when unrelated props change.
* Rail worker builds #64 in pure simulation, with synthetic crossing tests first. Advance inside Traffic.Step at 20 Hz before claims, independent of Director and camera. Derive pose and every car from path distance including tail overhang and curves. Keep the clock aligned across variable traffic warm-up, start, restart, pause, single step, accelerated mode, replay and Unity physics. Log epoch, world and service seeds. Resolve scheduled movement and stopping from feasible acceleration curves. Reserve conflicts before the stopping horizon. Avoid per-car network scans.

### G2 · Traffic, light rail and player access

1. One traffic integration worker owns Traffic, SurfaceFlow and Signals. Precompute stop, conflict and clear stations for each intersected lane, including turn pockets, both sides of a lane change and upstream connectors. Model open → warning → lowering → protected → tail clear → raising → open. Trigger flashers and sound early enough for the fastest approach to brake comfortably. Hold new entries, drain committed vehicles, preserve legal yellow and all-red intervals, gate right-on-red and prevent blocking the box with a downstream-space reservation. Include a hard movement bound behind the stop line for uncommitted NPCs. Exclude conflict areas from initial fill, spawning, lane-change shortcuts, rejoin and recovery.
2. If downstream storage is full, stop before entry. A committed NPC gets priority to clear. If it cannot, hold the train upstream while it can still brake and expose the cause. The player can still intrude and collide. Never clear an obstruction by invisible deletion. Track all overlapping train reservations until the last tail clears, suppress false reopenings and provide discharge time between services. Do not hold a crossing for an entire station dwell. Report crossing ID, position, state, train, predicted and actual closure, queued vehicles, oldest wait and release cause in the existing feed.
3. After shared #64 primitives pass, assign #85 to a line worker using the same timetable, interlocking, gate, cost and rendering APIs. Test terminal reversal and close crossing pairs before enabling both services together. Assign #86 to the physics worker once both alignments are available. Split ballast from CityGeometry's asphalt batch and reuse PlayerCar loose-surface mechanics with bounded drag, traction and vibration. Use a smooth flush light-rail bed. Check seams with wheels and high-speed impacts. Keep solid colliders independent of visual culling and use interpolated, swept physics poses between simulation ticks.
4. Review road claims, train safety, junction timing and recovery independently. Run short Director-off smoke drives at Home, Narrows, H2, H3, L3, L5 and both rail decks. Confirm both services run and gates reopen. Fix crashes, broken routes, missing collision or unsafe spawn before handoff.

**Early Windows handoff immediately after G2.** Target Builds/Sprint34-Early/BeThereInFive.exe at 2564 × 990. Notify the owner as soon as playable with the actual absolute path, seed, quick drives and known gaps including GPS work still in progress. Preserve this build. Continue without waiting for QA. No ZIP. No extended validation before this milestone.

### G3 · #77 navigation and delay integration

The navigation worker can develop fixtures and corridor matching against G0 contracts earlier. Finish recovery with the actual #69–73 and #86 geometry. Review independently before final validation.

* Navigation.Match currently checks a 35 m neighborhood, lane half-width plus 1.2 m, 2.4 m vertical difference and a heading dot product. CommuteGame supplies body forward, then passes MatchedLane into other systems. Keep continuous player pose and map marker, actual occupied surface, observed travel corridor and legal route anchor distinct. Never report a hypothetical recovery point as physical presence to the Director.
* Pair opposing lanes only on physically continuous roads. Score signed longitudinal progress, recent velocity, heading at low speed, level, connector continuity, barriers and previous route. Prefer the planned direction through temporary lateral moves, stops and intersections. Freeze direction near zero speed. Use sustained progress and hysteresis to recognize a real reversal or a missed connector. Reset history on deliberate placement. Preserve route revision, upcoming maneuvers, distance and ETA through a pass. Never invent a legal crossing of a median.
* When detached, use a bounded spatial search over nearby reachable road edges and authored access points, including exits ahead and behind on the same rail span. Reject incompatible elevation, cliff, fence, building, platform, guardrail, unsupported drop or divided carriageway. Check vehicle-width clearance along the recovery leg. Price accessible recovery plus legal onward time. Draw a distinct approximate recovery segment and maintain remaining distance and ETA. If no credible exit exists, retain the last legal plan with explicit uncertainty, avoid drawing a false straight path and retry at bounded intervals. Automatically reattach on entry. Never recommend the tracks, force movement or invoke respawn.
* Traffic.Observe and TrafficSample.WithCosts must carry immutable crossing forecasts through snapshots. PlayerRouting.LaneSeconds currently accounts for junction wait. Add only residual rail delay at stations actually traversed, including partial legs and lane changes. Separate gate wait from measured queue delay and avoid double counting slowed speeds. Preserve stale reports, true versus reported ETA, preferences, offers, map controls and Director behavior. Test arrivals either side of closure and a vehicle already beyond the gate.

## G4 · Evidence and release gates

Begin with the Director disabled. Use the same world, demand, warm-up, clock, camera, resolution, settings and machine for controls. Keep raw logs locally. Record revision, seed, route, simulated ticks, reproduction commands and concise results per ticket. No results below are claimed for the proposed city.

| Gate | Runs and acceptance |
|---|---|
| Geometry and routing | Full relevant Unity EditMode suite and TrafficBench regional, legacy, freeway, signal, routing and movement regressions. Diff road and connector topology and station heights against main. Check all gate intersections, both directions, ramps, stacked decks, support and player envelopes on seed 197 and held-out worlds. No new illegal transitions, unsupported cars, trajectory jumps, clipping or lost routes. |
| Director-off rail stress | Isolate each gate, then all eight. Force long freight, followers, simultaneous opposite light trains, dwell, partial spillback, right turns, changing lanes, a blocked exit and back-to-back closures. Observe several cycles at each density. Track individual pre-closure queues until served, tail clearance, first movement, last original car, upstream starvation and throughput. After bounded demand stops and downstream release, require full drain. Under continuous demand require forward progress and explain every exceptional wait. Save first divergence and wait dependencies. |
| GPS regression | Drive both directions in the opposing lane, shoulder and grass, stop sideways, pass a junction, reverse for real and miss a turn. Test bridged roads, a blocked median, rural field, cliff, downtown enclosure, H3 to the north bank and L3 to L4. Assert unchanged revision and no spurious U-turn during passing, continuous marker and estimates, legal onward legs, bounded fallback and automatic reentry. Profile search time and allocations. |
| Determinism and controls | Replay exact inputs at normal and accelerated speed, pause, step, restart and vary visible train count. Compare tick hashes for consists, queues, crossings, trips and routing. Same configuration must reproduce. With infrastructure off compare legacy parity. With it on expect changed traffic and ETA. Check diagnostic feed, export, F2–F9, live tuning and restart. Then run disabled versus intensity zero, Solo, full matrix, true/reported ETA and existing Director compatibility. No #84, #74 or #82 implementation. |
| Endurance and performance | Release TrafficBench at 1,000, 3,000 and 5,000 vehicles, all choices, at least 1,800 simulated seconds plus drain, seed 197 then held-out traffic seed 311. Add a two-hour high-density crossing soak. Collect p50/p95/p99 tick and route costs, queue lengths, completed trips, stop outliers and memory. Repeat noisy measurements. Investigate sustained p95 regression above 10% versus a fresh paired control as a proposed review trigger. Preserve the 50 ms simulation budget. |
| Windows player | Serialize physical route drives and 30-minute observer audits at the three densities. Run rendered 1× passes with diagnostics open and closed, measure main thread, physics, frame percentiles, memory and GC. Batch mode alone cannot establish frame cost. Drive the street and rail cases above, including a train encounter on the freight bridge, side impacts, station edges and voluntary recovery. Repeat with existing Director enabled after off-mode acceptance. Separate automation limitations from observed failures and owner QA. |

### Comparison anchors and known risk

[Sprint 3 evidence](../sprint-3/plan.md) records zero-intensity Freeway probe p95 tick times of 0.799 / 2.155 / 3.668 ms and 3,020 / 5,825 / 7,261 journeys at 1k / 3k / 5k over 1,800 s. Those are historical references. Rerun a matched disabled control. Expect scheduled closures to redistribute queues and increase some ETAs. Do not excuse illegal movement, indefinite closures or unexplained collapse as intended delay.

The old Windows 3k audit reached 1,783.7 seconds maximum stop even at zero intensity. The scripted 1k freeway control stalled at 2,907 m and Backroads failed after reversing. Trace these on main before comparing. Use fixed-position and manual probes too. Report baseline defects separately and resolve any interaction that prevents the new crossings or routes from working.

### G5 · Review and release

Keep the durable record current at every gate. Track ticket acceptance, worker ownership, independent findings, fixes, outstanding approvals, branch, commit, next task, test evidence and session metrics. Use logical issue-referencing commits and update GitHub tickets as work lands. Regenerate the final map from actual fitted geometry. Deliver the summary, comparisons, limitations, review checklist and verified Builds/Sprint34-Review/BeThereInFive.exe separately from Early. Open one ready-for-review epic PR with individual Closes lines for #83, #69, #70, #71, #72, #73, #64, #85, #86 and #77. Document pending manual validation. No merge until owner QA and explicit approval.

No passenger simulation, detailed signaling, damage, policing, active parking lifecycle, future animal or pedestrian systems, Director train control or new targeting. Keep the current sprint focused on infrastructure that operates on its own.

