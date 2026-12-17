*Living design document · Sprint 3.75 — Geography Matters · Draft 0.1*

The city should be capable of ruining your commute entirely on its own. God is just there to make it personal.

# 1. Founding decisions

- Original fictional world, not a GIS import or replica of a real city.

- Starting world size: 10 × 10 km (100 km²), up from 36 km². Traffibob may propose larger dimensions (e.g. 12 × 12 or 15 × 15 km) or other sizes as needed for coherent geography and destinations. No fixed upper size mandated; justify the proposed footprint, commute distances, traffic density, generation and runtime performance at the master-plan approval gate.

- Atlanta-inspired freeway topology combined with San Diego-inspired terrain.

- Geography first: roads connect useful destinations and respond to real terrain constraints.

- Prioritize naturally frustrating but functional traffic. No permanent deadlocks or invisible barriers.

# 2. The Perimeter

A complete, bidirectional beltway around the metropolitan core, connected to interior freeways and external highway gates. Both clockwise and counterclockwise journeys must be viable for suitable origin/destination pairs. The loop is not the world boundary: meaningful destinations and neighborhoods exist outside it.

Interior freeways should provide shorter but potentially congested routes through the city. Consider a shared downtown connector, major freeway-to-freeway interchanges, closely spaced ramps, and lane reductions that create natural bottlenecks. Surface arterials and backroads must remain useful alternatives.

**Candidate dimensions, not approved specifications:** roughly 7 × 7 km beltway envelope, 25–28 km loop, two to three standard through lanes per direction, wider major interchanges. Exact alignments, lane counts and exit spacing remain open.

## Ramp and interchange variety

Avoid uniformly long freeway ramps. Include compact urban entrances and exits, shorter acceleration/deceleration sections where feasible, and longer sweeping ramps where speed, elevation or terrain warrants them. Vary curvature, grade, lane count, merge geometry and queue storage; validate legal connections, truck performance, safe gap acceptance and eventual discharge. Include both cloverleaf and four-level stack interchanges, with multiple major freeway crossings as appropriate. Consider trumpet, diamond and other interchange forms suited to local topology. Preserve the visual identity and useful gameplay of the existing cloverleaf and stack without requiring their exact alignments. Include free-flow offramps that feed directly into a new, continuous arterial travel lane without a stop sign, traffic signal or immediate forced merge. Vary these alongside signalized ramp terminals, yield-controlled connections and conventional merges. Ensure lane continuity, downstream turn access and matching signage/GPS connectivity.

# 3. It's All Uphill From Here

Inspiration: southbound I-805 climbing out of Mission Valley, with I-8 traffic merging during the climb. Recreate the frustration, not the literal interchange.

Build sustained freeway grades with coherent valleys, plateaus and terrain cuts. Include a major uphill merge and consider a second significant climb. Loaded trucks should naturally lose speed and require longer merging gaps; cars should respond to resulting queues rather than arbitrary road-specific speed penalties.

**Candidate profile:** 5–7% grade over 1–1.5 km of horizontal distance, approximately 50–105 m elevation gain. Validate vertical curves, traction, road support, visibility and eventual queue discharge. Preserve useful three-to-two-lane bottlenecks like the one discovered in Sprint 3.5.

## The Valley — Future Floodzone

Build a substantial river valley with a freeway following the low valley floor, higher residential mesas and useful surface-road overpasses crossing above the freeway. The valley should shape development, rail and road alignments and provide a natural setting for the sustained freeway climbs. Preserve the enjoyable experience of driving across a freeway from above.

Design for future weather and flooding (#91, Sprint 4.25) without implementing weather in 3.75. Use a consistent world elevation reference in metres for terrain, actual road surfaces, bridge decks, underpasses, rail, parking and destination access. Identify river-connected flood basins, low points and drainage catchments. Future configurable water levels should inundate connected low-lying surfaces according to their elevation and water depth, not indiscriminately flood every object below a global Y coordinate. Elevated bridge decks remain usable when the ground below is submerged, provided their approaches remain dry.

Provide meaningful high-ground alternatives between residential areas and employment destinations. The master plan should identify candidate flood extents at several water levels, vulnerable freeway segments and underpasses, dry crossings and legal detours. Validate that intended flood scenarios retain at least one usable route from player home to work, including destination access; future GPS and NPC routing must account for flooded links. No fluid simulation or weather implementation required in this sprint. Exact valley location, flood elevations and route alignments remain open.

## Road engineering — Geography is the barrier

Make road tunnels, underpasses and overpasses recurring, useful parts of the road network. Roads should feel like real infrastructure, not racetracks enclosed by continuous guardrails. Use physical geography and appropriate street construction to define road edges.

- Ground-level urban and suburban roads: curbs, sidewalks, buildings and vegetation; no routine guardrails.

- Rural roads: gravel shoulders, drainage ditches, fences, trees and uneven terrain; allow plausible off-road access.

- Mountain roads: excavated rock faces meeting the road edge, terrain cuts, steep embankments and retaining walls. Use guardrails only where exposed drop-offs warrant them.

- Tunnels: solid walls, supported portals, adequate clearance, lighting and physical collision geometry. Tunnel walls provide the natural constraint.

- Bridges and overpasses: structurally supported decks, visible thickness, columns or abutments and appropriate parapets or safety barriers.

Avoid decorative rock formations separated from the road by unnecessary barriers, unsupported pavement, invisible walls and blanket guardrail placement. Design useful through routes and alternate crossings at different elevations. Tunnel congestion and constrained mountain roads should naturally limit bypass opportunities while preserving eventual traffic discharge. Exact locations and dimensions remain part of the master plan.

# 4. Big Rig Energy

[Issue #110](https://github.com/danielwatsongt/traffic-game/issues/110) covers articulated heavy trucks, loaded/unloaded performance, grade-dependent speeds, collision geometry and freight routing. Trucks favor the rightmost two legal freeway lanes. Their length and slow acceleration should naturally obstruct exit access and create slow overtakes. Freight destinations include warehouses, airport cargo, farms and external gates. Candidate fleet share: 5–10% of moving freeway traffic, configurable.

# 5. Districts and destinations

Required ingredients, not yet placed on a final map:

- Downtown employment core, dense blocks, large arena and approximately five functional parking garages.

- Residential neighborhoods with household driveways, curb parking and scheduled commute departures/returns.

- Priority arterials and single-lane one-way streets, including parallel-parking friction.

- Regional airport with runway, terminal, access roads, parking and pickup/dropoff loops.

- Peripheral stadium with ordinary access and parking; special event schedules later.

- Industrial and freight districts, rural farms and cattle crossings on useful routes.

- Mountains, valleys, river crossings, bridges, underpasses, freight rail and light rail.

## Downtown — The Concrete Jungle

Inspiration: Third Avenue near Island Avenue in downtown San Diego. Continuous street walls should dominate downtown: adjoining buildings of varied widths, heights and styles, built directly along narrow sidewalks. Generate buildings by block frontage rather than scattering isolated towers on grass. Solid building footprints prevent arbitrary cross-block shortcuts; occasional plazas, alleys and standalone landmarks provide variety.

Use asymmetric curb parking extensively: diagonal spaces on one side and parallel spaces on the other. Both must be functional, with physical parking maneuvers, reversing vehicles, occupancy and temporary travel-lane obstruction. Sidewalks should have trees, meters, benches, trash cans, utility boxes, streetlights, planters and occasional outdoor dining, with physical obstacles and usable pedestrian space.

A substantial portion of downtown should use one-way streets. Candidate reusable street templates:

- Downtown local: two-way, one travel lane each direction, angled parking on one side and parallel on the other.

- Downtown one-way: one travel lane with curbside parking.

- Downtown collector: two lanes in one direction, mixed parking.

- Major arterial: multiple lanes, limited curb parking.

- Service alley: narrow rear access, loading bays and delivery vehicles.

Exact widths, one-way proportions and grid orientation remain open. Ensure legal circulation, garage access, missed-turn recovery, pedestrian crossings and eventual queue discharge. Coordinate with #95, #102, #105, #107 and #109. The desired gameplay is naturally constrained streets where a vehicle backing out of an angled space or struggling to parallel park can briefly hold up an entire block.

## Rail — The Metro and the Freight Corridor

### Light rail metro

Expand the existing light rail proof of concept into a connected metropolitan transit network. Include multiple downtown stations, underground tunnels, surface-running segments and useful suburban connections. Consider elevated or bridged segments where terrain warrants them, and stations serving major destinations such as the arena, stadium and airport. Predominantly double-track operation is a proposed design direction; exact routes, station counts and service frequencies remain open.

Provide concealed tunnel portals and legitimate staging/dispatch locations so the Director can introduce trains out of sight and time their arrival at surface crossings. Trains must emerge and travel physically along valid tracks, respecting occupancy, separation and crossing protection; no visible spawning or teleportation. Preserve existing rail powers and diagnostics through migration.

Include a segment of light rail running in the median between opposing freeway carriageways, physically separated from road traffic. Consider a median station with pedestrian bridge access. Integrate track clearance, grade separation, portals and transitions to the wider metro network.

### Heavy freight rail

Build a continuous double-track freight corridor straight through town, linking external rail connections and industrial destinations. Both tracks support independent opposing movements and long freight consists. Include meaningful at-grade road crossings as well as grade-separated alternatives. Crossing gates must remain closed whenever either track is occupied or an approaching train requires protection. Support successive opposing long trains with uninterrupted gate closure, including Director-coordinated timing, without unsafe gate cycling or permanent deadlock.

The signature frustration is waiting for a long freight train to clear only to discover another equally long train arriving in the opposite direction. Ensure legal detours remain available, with meaningful travel-time tradeoffs. Integrate rail geometry, actual track/deck elevation, tunnel clearance, stations, crossings, GPS delays, NPC routing and deterministic validation into the master plan. Exact alignments and consist lengths remain open.

## Suburbs — American Sprawl

Include one or two substantial suburban districts with large multi-building apartment complexes, single-family neighborhoods and car-oriented commercial centers. Large apartment buildings and their parking facilities should generate meaningful residential departure and return waves through a limited number of access points.

Build big-box retail buildings with enormous functional surface parking lots, strip malls, shopping centers, delivery access and concentrated driveway traffic. Consider gas stations and drive-through restaurants as additional destinations; detailed business-specific behavior is a future option. Use fictional retailers and placeholder architecture in 3.75. Reserve useful locations for future Honey-Do List errands. Include a signature big-box parking lot exit with only a stop sign onto a fast-moving priority arterial: no traffic signal, legal left turns across opposing traffic, and strong left-turn departure demand. Vehicles must wait for acceptable gaps in both directions, creating natural queues without permanent deadlock.

Main suburban arterials should carry substantially more traffic than local residential streets, collecting trips from apartments, neighborhoods and commercial destinations. Candidate cross-sections are four to six total through lanes, with turn pockets, medians, major signals and stop-controlled side streets where appropriate. Connect districts to the Perimeter and provide meaningful alternative access routes. Generate congestion from actual destination demand, parking arrivals/departures, turning movements and merge conflicts rather than arbitrary stationary traffic. Reuse the persistent parking and trip lifecycle; lots must be physically driveable and have legal entrances, aisles and exits. Exact district placement, capacity and arterial widths remain open.

## Signage and signals — Municipal Traffic Engineering 101

Build recognizable US-style intersection infrastructure: roadside poles and long overhead mast arms, lane-aligned signal heads on major approaches, overhead lane-use signs and matching pavement arrows. Clearly communicate exclusive left/right turns, through lanes, shared movements and multiple turn lanes. Include advance lane assignment signs where drivers need time to choose, one-way and do-not-enter signs, street names, stop/yield signs, speed limits and consistent freeway destination/exit signage.

Correct the existing two-aperture traffic signal model. Standard vertical circular heads have three distinct fixed lenses: red at top, yellow in the middle, green at bottom. Inactive lenses remain dark; colors do not migrate between apertures. Protected-turn heads use distinct red, yellow and green arrow indications in appropriate fixed positions; use separate or combined movement-specific heads as appropriate for protected/permissive operation. Do not arbitrarily morph circular indications into arrows. Provide visible, correctly oriented heads for each controlled movement and lane-aligned heads at major multi-lane intersections.

Generate signage, pavement markings and signal head assignments from the same authoritative lane connectivity and permitted movement data used by NPC routing and GPS. Signal visuals must reflect actual controller state, including protected turn phases, yellow clearance and all-red intervals; never show conflicting permissions. Preserve safe right-on-red and permissive-turn behavior where allowed. Audit every approach for agreement among signs, markings, legal lane connections and displayed signal indications. Use reusable placeholder assets now; final art polish remains Sprint 4.

## Civic life, recreation and questionable shortcuts

All of the following locations are approved world ingredients. Build useful physical layouts, ordinary destination traffic where applicable and placeholder assets in 3.75; specialized schedules, character animations, emergency behavior and advanced damage can follow later. Distribute them across districts rather than clustering every destination downtown.

- Municipal sports complex and neighborhood parks: soccer fields with solid goals and snag-capable nets where feasible, baseball diamonds and backstops, playgrounds, picnic furniture, trees, paths, parking and selective bollards. Future active matches and spectators should safely scatter from vehicles in cartoon fashion.

- Skateparks: physically driveable bowls, ramps, banks and rails where accessible; geometry and vehicle traction determine whether a car can escape. No artificial stunt boosts required.

- Schools: campuses, drop-off/pickup loops, bus access, parking, crossings and localized demand. School buses and specialized schedules can follow later.

- Construction sites: fencing, scaffolding, excavation, barriers, gravel access and deliveries; tempting but imperfect shortcuts.

- Wealthy hillside neighborhoods: steep driveways, winding narrow streets, retaining walls, views and meaningful residential access.

- Industrial districts: warehouses, loading docks, storage yards, freight sidings and truck maneuvering space.

- Municipal golf course: rolling fairways, sand bunkers, ponds, trees, cart paths and narrow bridges; grass is not automatically a fast shortcut.

- Hospital: emergency access, patient/visitor parking and ordinary trips; reserve ambulance behavior for later.

- Multiple fire stations distributed across the city; reserve emergency dispatch behavior for later.

- Car dealerships: large lots with physical parked vehicle obstacles.

- Cemetery: winding access roads and physically displaceable headstones that significantly slow vehicles through collision and resistance; use non-gory environmental physics, not invisible barriers.

- Self-storage facilities: narrow access aisles and dead ends.

- Farmers market: space for stalls and future periodic street closures.

- Car wash: access and queue storage, with potential spillback onto roads.

- Hotel district: airport-related trips, parking and pickup/dropoff access.

- Western coastline: Pacific-inspired ocean forming the natural western world boundary. Include a wide sandy public beach, beachfront boardwalk with pedestrian activity, shops, parking, limited access streets and an oceanfront skatepark as a candidate location. Include a separate coastal cliff district with affluent homes, steep winding roads, retaining walls and ocean views. Consider a scenic north–south coastal highway linking these districts with limited inland connections. Use inexpensive animated ocean waves, shoreline foam and optional ambient surf audio rather than fluid simulation. Beach sand and cliff geometry must affect vehicle traversal; water entry requires recovery. Reserve detailed seasonal demand and final visual polish for later. Exact shoreline shape and district placement remain open.

### The Bay District

Include a Mission Bay-inspired coastal lagoon on the western side of the world, with irregular islands, peninsulas, inlets, beaches, marinas, affluent waterfront neighborhoods, recreational parks and resort destinations. This is an original fictional layout, not a geographic replica. Use bridges, causeways and narrow coastal roads to connect meaningful destinations, creating natural chokepoints and cases where nearby destinations across water require substantial road detours. Include a beachfront peninsula and consider a recreational island with limited road access. Maintain legal alternative routes where appropriate; avoid artificial dead ends and unnecessary barriers. Integrate the bay with the coastline, terrain elevation and future flood planning. Basic animated water is sufficient; boats and specialized marine simulation are not required. Exact shoreline, islands, road alignments and resort placement remain open.

Make off-road surface behavior and obstacle collision meaningful: grass, sand, gravel, slopes and physical props should affect speed, traction and recovery. Avoid blanket barriers that prevent experimentation. The player may attempt absurd shortcuts, but terrain and objects determine the outcome. Preserve performance with appropriate sleeping/static physics and activate movable props locally; advanced destruction and vehicle damage remain later work.

## City character and connectivity

Vary development density deliberately: dense downtown, sprawling suburbs, quiet residential streets, sparsely populated mountains, open agricultural land and undeveloped natural areas. Do not fill every available area with roads or buildings.

Include a suburban corporate office/business park as a second major employment center, generating directional commute demand outside downtown and making the Perimeter useful for ordinary NPC trips.

Include small residential roundabouts and larger multi-lane arterial roundabouts with legal lane connectivity, yield behavior, signage and physical landscaped center islands. Connect sidewalks, crossings, stations, parks, shops and parking into a usable pedestrian network; localize pedestrian simulation for performance.

Provide recognizable landmarks for navigation, such as a water tower, distinctive skyscraper, mountain radio towers, major bridge, lighthouse and oversized fictional retail signage. Exact landmark placement remains open.

# 6. Traffic as a consequence of land use

Generate trips between meaningful origins and destinations. Morning residential departures, employment arrivals, parking dwell and return journeys must produce directional congestion. Parked vehicles retain identity and are not automatically replaced by new moving vehicles. Design for ordinary traffic to create interesting queues before the Director intervenes.

# 7. Open design decisions

- City name and district names.

- Terrain skeleton: mountain locations, valley orientation, river path and elevation range.

- Beltway shape, interior freeway corridors and interchange locations.

- Placement of airport, stadium, arena, industrial zones, farms, residential districts and player home/work.

- Surface-road hierarchy, downtown grid, rail alignments and crossing locations.

- Target commute lengths, population distribution and route diversity.

# 8. Planning and implementation gate

[Sprint 3.75 epic #97](https://github.com/danielwatsongt/traffic-game/issues/97) and [master plan #98](https://github.com/danielwatsongt/traffic-game/issues/98) govern implementation. Approve annotated overhead maps, terrain profiles, route alternatives and gameplay exposure before rebuilding the city. Preserve existing simulation, GPS, Director, rail, parking, diagnostics and deterministic replay through migration. Final art, weather, vehicle damage and campaign content remain later work. Keep #81 open for integrated balancing.

## World authoring and master-plan deliverables

Author the world in logical districts using reusable definitions for terrain, roads, intersections, buildings, destinations, parking and rail. Avoid a monolithic generator that makes local edits require rebuilding unrelated city logic. Support incremental district additions and edits, spatial partitioning, rendering LODs, localized physics activation and scalable NPC simulation. Benchmark the proposed world footprint and traffic density rather than assuming performance scales with area.

Before implementation, deliver annotated terrain/elevation, land-use, freeway, surface-road, rail, flood, traffic-demand and gameplay-opportunity maps; major elevation profiles; and a technical plan covering world size, authoring architecture, migration and performance. Maps may be combined into readable layers. Identify conflicts, impractical requirements and proposed tradeoffs rather than blindly implementing the brief. Demonstrate meaningful route choices, destination access and high-ground flood alternatives. Obtain owner approval before full city implementation.

This manifesto records creative direction; GitHub holds implementation acceptance criteria. Revise this document as decisions are made. Candidate values are proposals until approved.
