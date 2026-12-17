# Breakwater • Geography Matters

**Sprint 3.75 | Approved V2 | 17 December 2026 | #97 / #98 | Construction accepted after exploratory QA**

[Final validation](acceptance.md) · [Driving guide](review.md) · [Review the built network](as-built.png) · [Open the visual atlas](atlas.html) · [Creative brief, verbatim](WORLD_CREATION_MANIFESTO.md) · [Measured baseline](routes.csv) · [Execution record](execution.md)

From the driveway you can see the fin on top of your office tower. Turn **away** from it and you get a fast run at the freeway, followed by a loaded truck trying to climb a bluff. Turn toward it and the queue outside a discount warehouse decides whether you make the light. Or follow the milk tanker through the fields. From the bridge you can look down at the freeway you just outsmarted. On the way home the second train arrives.

**Revision 02.** Review [the Narrows](12-narrows.png), [local streets](13-neighborhoods.png) and [nine rail gates](14-crossings.png) first. The opening commute has no fixed time limit in this proposal. The construction amendment below supersedes the earlier exploratory 10k proposal.

**Recommendation.** Approve the land divisions, crossing hierarchy and three commute corridors together. Reserve the right of way now. Make interchange fit, moving traffic and frame time earn the detailed lane counts in the first playable section. All numbers below are proposed design controls unless identified as observations. No geography carries forward. This is a new world with a separate version, a separate coordinate system and an unchanged legacy test fixture.

### Construction amendment • #97

New work packages #111 compiler and scaling, #112 movements and signals, #113 metro, #114 freight, #115 coast and civic, #116 suburbs, #117 express. Maintain the prior world as a regression fixture. First handoff is a driveable Windows geography preview. Keep implementing after handoff. No final merge without owner QA and approval.

**#117 • Northbound Spine express.** Add one free, physically separated left lane from south of B to north of S. Keep through traffic clear of all intermediate ramp lanes. Sign “EXPRESS • NEXT EXIT 9 CROWN • NO ACCESS B / 11 / S” before the entry decision, repeat at the gore and announce the return. Ordinary lanes remain available. Build the barrier from the same bounds used for rendering and collision. End only at the designated return. Vehicles reaching an inaccessible destination continue to 9 and legally return via Crown and southbound Spine. Evaluate lane-specific travel time and destination access before entry, keep actual and reported costs separate, then commit until the return. No jumping the divider, passing via an imaginary shoulder or GPS turns through the barrier. Match the signed next exit in both route guidance and the road graph.

Compare off/on matched runs with congested general lanes, ordinary traffic, a slow leader and a bounded stall. Check that rolling blocks use the correct carriageway, demand cannot spawn inside an occupied lane and incidents eventually clear. Record entry, exit, missed-turn recovery, time and throughput. Keep the optional express flyover out of the first design because S already has four levels and a protected climb.

## 1 • Land first

![Contour plan with coastline, bay, river and mountain divide](01-relief.png)

Use **12 km east–west × 10 km north–south**, 120 km² gross including the ocean. A western strip about 3 km wide buys us the entire lagoon, peninsula and headland. The middle 6.8 km holds the inhabited basin. The last 2.2 km lets a mountain road go somewhere beyond the beltway and gives the east gate a real freight approach. A 10 km square squeezes the interchanges against either the marinas or the mountain. Another 3 km north and south buys little besides longer trips, more drawn horizon and thinner traffic. Keep the south runway flat, the northeast nearly empty and the middle tightly connected. Do not scale population with the 3.33× increase over the old gross area.

Read the maps north up, coordinates **(east, north) km from the southwest corner**. Export into a centred metric frame with X = 1000(east − 6), Z = 1000(north − 5), Y = metres above a fixed local mean sea level. Route distance is horizontal unless specified. Junction dots reserve footprints. Lines through them indicate corridors, not corners to drive at speed. Allow transition easements and offstage staging tails beyond the playable bounds.

- **Tern Wash** drains west between shelves. Keep the broad river bends free of permanent buildings, with terraces for rail yards, marsh, flood meadow, trails and short slips down to the water. A north tributary irrigates Milk Flats. The main fault in almost every commute is the limited number of ways across this cut.
- **Crown Mesa** rises to about 80 m. Put the skyline at its lip, set the arena back on a lower terrace, step the blocks and preserve a view from the opposite bank. **South Bench** carries housing around 40 m. The airport sits southwest on a graded 14 m apron, away from the high ridges.
- **Switchback Range** has peaks around 200–215 m, a bowl on the far side, an inhabited shoulder and dry gullies toward the southern ranches. Cut the pass into the rock. Keep development out of the catchment above it.
- **The ocean** is the west limit. Wide sand south, a sheltered finger of expensive houses, two beach heads, a navigable inlet and a separate cliff road to the north. Kite Island gets a resort, public park and two narrow bridges. From Salt Hook take Kite or drive around the east shore. Leave the mouth open. The short lighthouse spur earns its dead end with parking, a turnaround, a view and a delivery address. No high-speed coastal bridge that erases the detour.

## 2 • Give roads a reason to exist

![Districts and destinations](02-districts.png)

| District | What the player finds and why NPCs go there | Ordinary access and working inventory |
|---|---|---|
| Juniper / southeast | Water tower, school, three apartment courts, detached homes, neighborhood playground and firehouse. Player driveway near (9.65, 2.60). | Two shared apartment exits for 480 bays, 340 driveway and 100 legal curb spaces in surrounding streets. Backing, morning bins and school crossings reach the first junction. |
| Oaks / northwest | Low density second suburb, soccer, baseball, library and school. Cemetery on the quiet northwest slope. | 300 driveways, 80 curb, two smaller apartment courts of 120 each. Local circle feeds Gate 4 or the Marina road. |
| Cartwheel | Oversized fictional orange cart sign, big box, strips, wash with 12-car stack, gas, drive-through, dealership, storage. | 480 main stalls plus 120 strip bays. Separate rear deliveries. South collector and stop-only main outlet. |
| Crown / Mercy | Fin tower, street shops, market, civic offices, 18,000-seat arena. Hospital and firehouse on Mercy terrace east of Spine. | Five decks plus ten-space work lot. Hospital has 160 visitor bays, service access and a second ambulance throat on the upper road. |
| Summit / Radio | Second job pole on the east shoulder. Offices facing the mountain, stepped hillside villas, transmitter service road. | 720 office bays across three campuses, two shared accesses to Crown and Saddle, 100 home drives. Leave the transmitter spur gated at its compound. |
| Foundry / Dry Creek / Dairy | Heavy repair, sidings, loading docks, storage yards, cattle, grain and cold stores. | 80 truck stands, 240 employee spaces, graded barn drives, fenced stock paths and open fields. Connect both ends of the yard. |
| Airfield / Layover | Terminal, hotels, rental staging, employee lot, cargo, third firehouse. | 180 short stay, 420 long stay, 160 staff and 180 hotel spaces. Hotel street returns to the airport without going back onto the Perimeter. |
| Bowl / north | 65,000-seat football shell with ordinary office, training and shop trips, four outer lots and a pedestrian plaza. | 4 × 300 marked bays, High and Oaks approaches, Saddle exit. Reserve fields for later overflow. No claim that 1,200 cars serve a sellout. |
| Strand / Kite / Marina / Cliff Point | Boardwalk shops, pier, skate bowl, marina berths, resort, golf and cliff villas. | 220 beach bays behind the boardwalk, 120 resort, 80 marina, 60 golf, 100 hillside drives. Deliver via alleys. Only two motor crossings of the promenade. |

**Make the civic sites playable in 3.75.** Add a municipal sports park south of Cartwheel, real goals and backstops, paths, picnic furniture, selective bollards and parking. Try simple net snag volumes only if stable. Give the oceanfront skatepark a drivable bowl, banks and rails. Give school sites separated bus and car loops, staff lots and walking routes. Put a fenced excavation, scaffolds and a gravel delivery entrance on East, with a second active site at Summit. Golf gets sand, water, cart paths and narrow bridges. Use tight dead-end aisles at storage, actual obstructing cars at the dealer, and winding cemetery lanes with locally movable, resisting headstones. Keep the market apron accessible off street for future closures. Preserve level crossings, continuous sidewalks, station stairs and accessible paths to entrances. Ordinary users walk, park and leave. Active matches, emergency calls, buses, seasonal crowds, demolition and advanced damage wait.

## 3 • Roads follow the terraces

![Freeway reservation plan and node key](03-freeways.png)

**Perimeter.** The two-way ring measures **24.64 km** along the revised centreline. It follows the lagoon margin, bends south of the Oaks school, threads the saddle between the Bowl and the mountain, sweeps away from Radio Peak and curves around Juniper before skirting the airport. The northeast has the largest cut risk. Move the arc down the shoulder if the retaining wall grows too tall. Leave straight bridge landings, signed decision space and stretches of constant radius. Use transition curves, sight and swept-path checks at detailed design. The splines reserve land.

From airport exit 7 to stadium exit 3, the west arc via the Narrows is 11.64 km and the east arc via Juniper and Summit 13.00 km. At 80 km/h the extra distance costs about 61 seconds. A single west-bank queue could reverse the choice. Spine is the shorter central alternative. Both loop directions stay continuous without taking a surface exit.

**Wash and Spine.** Wash tracks the river south bank and continues northwest via the Narrows as Coast. Spine bends around the yard and the bluff, crossing Wash at S. Three lanes each way on Wash east of T and southern Spine to 9. Ring has three each way between 1 and 2, 7 and B, and Y and 4. Elsewhere use two except on the shared section. At 4 the outer lane leaves for Oaks, with a corresponding add in reverse. Through counts exclude auxiliary lanes. Speeds to test in km/h are 95 open, 80 urban, 40–65 ramps and 30 loops.

### The Narrows • Tern Bridge to the Oaks fork

![The Narrows, plan and lane-by-lane movements in both directions](12-narrows.png)

**Why here.** Only one economical freeway shelf lies between Kite's marina and the west face of Crown Mesa. Let the airport-to-Oaks ring and the east-to-northwest Wash–Coast freeway share a crossing and the ledge above it. Running both independently would put a second bridge in the estuary and a parallel cut through the bluff. An east-bank overlap would crowd C's loops, the metro and the high-ground route. A downtown overlap would stack the new queue on the uphill merge. This placement makes a different part of town difficult at different hours.

**What drivers see.** Approaching from the south, two Perimeter lanes rise onto the river span. To the right, three lanes swing in from Wash. Both approach carriageways keep their lanes across the join. The first narrowing is visible beyond the bridge. There is no ramp yield, stop, slip road or entrance taper between the freeways. Northbound all five become one carriageway. Southbound is its own separated carriageway with the reverse sequence. Only auxiliary south ↔ east movements use the paired, grade-separated bypass connectors inland of T. Retain both through routes even if those connectors need longer approaches.

| Travel | Two full mainlines in | Shared section | Two full mainlines out, left to right |
|---|---|---|---|
| North from T (3.54, 4.65) | Perimeter 2 from airport + Wash 3 from S | 5 → 4 → 3 → 4 → 5 | Coast 2 to exit 5 and northwest gate, Perimeter 3 to Oaks, N and Bowl |
| South from Y (3.63, 7.43) | Perimeter 3 from Oaks + Coast 2 from northwest | 5 → 4 → 3 → 4 → 5 | Wash 3 to S and east gate, Perimeter 2 to Layover and airport |

**Stationing from either join, km.** Keep five across the first 340 m. Ease the inside lane into its neighbor by 0.60. Drop the outside lane from 0.92 to 1.18. Hold the three middle lanes continuously through a **780 m throat**. Open the outer lane at 1.96, full by 2.20. Add the inside lane at 2.43, full by 2.65. Separate the carriageways at 2.84. Nothing local joins or leaves inside. Place exit 5 about 1.16 km beyond Y on Coast, linked back to Marina and Crown. Sign the forks before the join, repeat after the second taper and mark destination lanes well before the gore. The three continuous lanes fan one left and two right northbound, two left and one right southbound. A northbound ring driver must move at least one lane right to stay on the ring. Preserve long legal lane-change windows and send a missed split to 5 or 4 for recovery. Test signed continuity in both directions with actual lane paths.

**Vertical reservation.** Set T at deck 19 m with the last bridge expansion joint before the first taper. Carry both Wash and southern ring approaches above +13 at the confluence. Target 23 m at km 0.60, 34 at 1.18, 49 at 1.96, 52 at 2.43 and 48 at Y. Cross Crown above the surface street near km 1.84, reserving 9 m surface separation, and bridge the island approach. Allow roughly 50–55 m total width over water for the five lanes each way, median and shoulders. Contract to about 34–38 m at the cut. Do not place a pier in the navigation gap. Preserve the sight line to a standing queue through the taper. Keep a recovery shoulder and signed pull-off beyond each fork.

**Where demand comes from.** Airport and hotel shifts toward Oaks, westbound yard workers heading to Marina, east-gate visitors bound for the coast and southbound households heading to Foundry overlap. Use real origin–destination trips from the demand ledger. Reverse the shift waves for the other carriageway. Start with a 40/60 split by approach, vary it to 60/40 and measure what actually arrives. Include cross-stream choices and slower loaded trucks returning to the outer legal lanes. No bonus demand for entering the Narrows and no mandatory obstacle.

**Test the cause and the escape.** With the Director off, benchmark each approach alone, then both, then a matched unconstrained five-lane control. Measure sustainable throat discharge Q from occupied runs. Test combined 10-minute waves at 0.8Q, 1.1Q and 1.25Q with ordinary trips, returning to 0.7Q. At 1.1Q the excess is one minute of Q and should clear in roughly 3⅓ minutes at that recovery rate if the downstream split stays clear. This is a conservation check, not a simulated result. Track entry and exit counts by branch, p95 delay and queue tail, rejected gaps, late changes, throughput, time to drain and any starvation. Require discharge on every branch and eventual return to baseline after demand subsides. If the tail routinely blocks 10 or 6, lengthen the receiving area, adjust taper spacing or keep four lanes longer before changing demand.

**Choose upstream.** Airport → Bowl can turn east at 7 or north at B. Westbound Wash can leave at S for Spine or 10 for West. Coast traffic can take 5 for Marina before Y. Oaks can use 4 and West. Surface streets remain open below the common deck. Give GPS the queue on the common link once and the correct fork-specific delay. Offer a real escape before the last legal diverge. The main home-to-work trip can miss this bottleneck entirely.

![Stack, loop, added lane and uphill merge diagrams](11-ramps.png)

### Interchange schedule

Each service junction has all four movements unless explicitly staged. Counts below are **per ramp**. Reserve 3.6 m freeway lanes, 3.3–3.5 m on arterials, outer recovery shoulder where space allows. Compact ramps target 130–220 m controlled-speed acceleration or deceleration plus 90–150 m storage. Sweeps target 320–550 m plus 160–240 m storage. These are simulation starting envelopes. Compare loaded truck speed at the gore, sight lines, sign distance, brake room and queue tails before shortening any. Combine nearby ramp terminals on a distributor if tapers overlap.

| Key | Form and movement | Queue or relief |
|---|---|---|
| S | Four-level stack. Wash 7 m, Spine 16, high lefts 25 and 34. Two lanes on the heavy westbound approach collector split into one north and one south. Remaining transfers one lane each. | Northbound direct ramp crosses river alongside Spine then merges into uphill outer lane. Keep the higher turning ramps clear of bridge piers. |
| C | Full cloverleaf. Four single loops and four direct rights, two-lane collector-distributors on both roads, physical split from mainline. | Weave happens on collectors. Extend south collector to 1. Test two trailers side by side and no stopped tail on the through lanes under normal demand. |
| T / Y | Directional mainline convergence and fork connected by the Narrows. Separate one-lane south ↔ east connectors at T. | Two independent route shields over one physical corridor. Suburban access outside the tapers. |
| N / B | Four-arm directional interchanges with paired flyovers and direct rights, one lane per turn, two-lane approaches to paired splits. | External north and south through gates. B gets wide cargo curves. Keep an independent through pair during heavy turning. |
| 1 / 2 | 1 split diamond tied to C, two-lane signal exits, one-lane entries. 2 hillside folded diamond with single ramps and yield right. | Apartment wave versus office arrivals. Reserve level terminal pads, truck climbing length at 2. |
| 3 / 4 / 5 | 3 two-lane exit diamond with paired protected lefts and single onramps. 4 single-lane roundabout diamond. 5 compact Coast diamond, one lane widening to two at signals. | Bowl lots distribute along the ring road, Oaks has a bypass around its school, 5 reaches Marina and west Crown via the hill collector. |
| 6 / 7 / 8 | 6 single-lane partial cloverleaf with yield slip. 7 airport trumpet feeding dedicated terminal distributor, two outbound lanes splitting before the loops. 8 conventional single diamond with turn pockets. | No airport pickup dwell on ramps. 8 and B share a parallel road where their footprints meet. |
| 9 | Compact split diamond plus a northbound single-lane right exit curling west across a separated structure over Spine to become **lane three westbound**. Two westbound receiving lanes upstream. Other movements use signals. | No stop, signal or forced merge at the lane addition. Carry the lane at least 600 m to East and through to Finch. Give two lane changes before the first critical left, or a signed next-block option. Eastbound remains three through the core. |
| 10 / 11 | 10 single diamond with signals on West above Wash. 11 single-ramp pair each side on Spine serving the south jobs, terminal turn bays. | Coordinate 10 with T and S. Tie 11 to B by distributor. Prevent a ramp queue from blocking the freight box. |

**Fit risk:** S–High is only 950 m, B–8 likewise. C is 1.13 km north of 1. Lay out the long distributors and tunnel clearances before frontage. First concession is to move the frontage terminals or consolidate local access, keeping the loop, both system forms and continuous added lane. Do not compress a truck merge into an unusable gap.

![Street hierarchy](04-streets.png)

![Three neighborhood street studies](13-neighborhoods.png)

### Inside the subdivisions

The new street studies reserve about **22.6 km of additional local centrelines**. These are initial line sums excluding the existing district arterials and private parking aisles. Resolve coincident segments and exact corner geometry in the district bake. Keep the regional plan legible by showing the detailed hierarchy on plate 13.

- **Juniper, 8.24 km.** A bent southern collector connects Milk to the eastern Parkway approach. Interior loops serve the water tower, school and playfield. The home driveway opens midblock, with a choice north to Parkway or west to Milk via the school street. The three apartment courts still share just two driveways. Do not give each building a new arterial cut. Preserve a second route past the firehouse and a neighborhood connection to Dry Creek.
- **Oaks, 9.23 km.** Follow the contour with looping western streets and two short courts. Shorter blocks around the school and station feed separate Green Line crossings. The lower east–west street at north 7.19 reaches West above the covered track. Carry the school walk across the local circle, then along the platforms. Keep through trucks on West.
- **Cartwheel, 5.13 km.** Use rear shop streets, a delivery loop, smaller mixed-use blocks and narrow storage aisles. The only direct public exit from the big box to Parkway remains stop-controlled. Rear traffic takes the longer collector route. Connect Juniper to the shops across Milk without sending residents onto the freeway.

Give each cluster two legal ways to the wider district, even where individual driveways or courts have one mouth. Use roughly 100–220 m residential blocks, longer contour loops, 25–35 km/h streets, short walking cut-throughs, hydrant and corner clearances, driveways, legal parking and low-speed uncontrolled or stop-controlled intersections. Keep at least two straight 150 m service runs per residential district. End short courts in supported turnarounds. Audit every house, delivery bay, school loop and curb return, including a blocked outlet and occupied rail gate. Measure local versus arterial volumes and cut-through travel times. Move a connection or calm it physically if a residential shortcut becomes the default heavy route.

**Surface hierarchy.** Crown and High have three lanes each way in their major sections, medians with protected pockets, 60 km/h, signals at major roads only. Taper High north of Mercy and south of Parkway. Juniper Parkway, West and Shore run two each way at 50–60 km/h with local narrowing to one each way at the waterfront. The mountain, farm and island roads are two-way single lanes per direction, 35–65 km/h depending on visibility. Protect actual overtaking straights. Use local 25–35 km/h. Maintain a continuous two-lane-per-direction route on Parkway from 1 to High. Align circles to slow entry, yield to circulating traffic, sign lane-to-exit paths before splitter islands and keep the landscaped centres solid. Layover gets two circulating lanes with truck apron, Oaks one. Never route a driver through an unmarked lane cut.

**Cartwheel test.** The store lies south of Parkway at east 8.1. Left turns head west across the eastbound pair into the westbound lanes toward High. No median refuge or light at the exit. Require full stop, pedestrian clearance, sight distance, acceptable time to all conflict points and receiving space. Feed westbound departures heavily. Signals up and downstream generate real gaps. Preserve the slower rear exit to the school collector and a right-turn recovery loop. If the head driver never clears, retime upstream platoons or change demand and storage. Never award an unsafe gap.

## 4 • The last 500 metres

![Crown street directions, garage courts and work access](08-crown.png)

Run two-way streets east–west, alternating one-way north–south. Gate runs north and East south, both two lanes. Seven of the nine mapped north–south streets are single file. Elm splits at the arena. Use signed turns via Gate or Bee around the footprint. Extend the main avenue across the plate. Generic beige blocks stand for development envelopes. Open the marked square, alleys and courtyards within them.

**Arrival.** From the east, move left before Finch, take the protected southbound turn, enter the ten-bay lot on the left and finish only after the existing parking dwell. The map's W is a district waypoint, the actual lot sits at about (5.49, 6.31). Miss Finch and take Ash south, Market east, enter from Market. Exit via Market east, Oak north, Crown east. Sign the legal detour before the turn, keep the GPS matched to the current floor and direction and recover a wrong-way player at a forward legal opportunity. No finish on the street or on another deck.

| Deck | Catchment | Entry → separate exit | Floors × net spaces |
|---|---|---|---|
| G1 | Arena north | Gate → Market | 4 × 60 |
| G2 | Market / shops | Bee → Court | 4 × 55 |
| G3 | Civic / work overflow | Bay → Market | 5 × 56 |
| G4 | Fin offices | Oak → Pine | 4 × 65 |
| G5 | Hotels / arena east | East → Dock | 4 × 60 |

**1,240 net stalls.** Start the concentrated test with 200 actual cars in each deck. No exceedance even in G2. Recheck counts after columns, stairs, accessible bays, turn radii and ramps. Each roughly 160 m block can hold a 75 × 65 m structure, two separate 80–110 m internal queue courts, and street frontage. Target 2.7 × 5.5 m stalls, 7 m aisle, 3.4 m floor pitch, 2.5 m clear below beams, 10% ramps with eased ends and 34 m minimum tangent-equivalent run per floor. Decline trucks at signed alternatives before entry. Walk and drive every floor. Include displaced and double-parked vehicles in bay availability. If full, divert before entering or queue in the court.

**Street life.** Build varied contiguous façades from frontage lots with hard footprints, narrow but passable sidewalks, corners clipped for sight lines and occasional alleys, loading slots, dining and plazas. Place meters, trees, lights, bins, benches, planters and utility boxes outside the clear walking strip. Market has one 3.2 m lane each way, angled bays on one side and parallel on the other. Single-file streets have a 3.4 m moving lane with parallel bays and selective loading gaps, collectors two 3.25 m lanes with mixed parking. No stalls through a driveway, hydrant, stop line or sight triangle. Use a full-scale vehicle backing into a queue, seeded poor alignment, retries and safe abandonment. Drivers ahead may also turn slowly or indicate late or never. A block should briefly become unbearable, then move again.

**One authority for directions and indications.** Bake the exact incoming lane → connector → outgoing lane relation, permitted turns, phase, pedestrian conflict set and priority once. Generate pavement arrows, lane-use boards, overhead mast arms and lane-aligned heads, advance assignments, street names, wrong-way/do-not-enter, speed, yield, stop and freeway guide signs from it. Replace two apertures with three fixed lenses red above yellow above green. Dark inactive lamps. Give protected movements their own fixed arrow aspects. Show yellow and all-red from the live controller. Keep safe right-on-red after stopping where allowed and permissive turns only on clear conflict checks. Audit every approach by frame against GPS, NPC permission and the controller, including shared lanes and dual turns.

![Landside, stadium, store and apartment circulation](10-access.png)

**Airport.** Reserve east 3.6–6.1, north 0.25–1.55 for a 2.25 km east–west runway, parallel taxiway, apron, fenced service strip, terminal, ends and loops. Keep any future extension subject to obstacle review. Gate 7 from the ring and High via the east service road are independent approaches. Split arrivals and departures with bypass lanes, separate signed short/long term aisles, taxi holding and pedestrian bridges. Keep cargo trucks outside both loops. Protect the runway from cars with real fencing, controlled service gates and graded setbacks. No flight simulation.

**Venues.** Bowl has four drivable lots branching from a clockwise circulation road, three access legs and pickup space on the plaza side. Avoid a single shared exit signal. Arena has a one-way recessed Dock pickup loop with a passing lane, a loading alley, G1 and G5 via separate streets and a short walk to rail. Test trips from homes and gateways, turnover and spillback before any crowd system. Later sellout demand must account for passengers, rail, satellite lots and unserved demand. Do not quietly equate seats with parking spaces.

## 5 • Vertical design and future water

![Road elevations, crossings and tunnel cover](09-profiles.png)

Use local chainage in kilometres from the named start. Heights in metres are **finished surfaces**. Relief contours are preliminary, before grading. A profile point takes precedence over a contour. Fit smooth crests, sags and bank transitions around the controls, with long enough sight lines to stop for a truck tail. These diagrams reserve separations. No structural or drivability certification is implied.

| Segment | Control and consequence |
|---|---|
| Spine north from S | At 0.50 km bridge deck 16, at 0.70 merge 18, at 1.90 crest 90, then exit 9 at 2.32. Net +72 / 1,200 = 6%. Start with 120–180 m eased curves, tune tangent grade to preserve net rise within a 7% ceiling. Carry Crown below at about 79. |
| High north from Parkway | At 0.55 deck 24 over freight railhead 13, 1.13 deck 21 over Wash 9, 1.74 deck 23 over river. Then 28 to 70 over 1.25 km, +3.36%. Open sight lines over stopped traffic below. |
| West north from freight gate | Gate 13, dip 8 at 0.31, 19 over Wash at 0.58, 21 over water at 1.12, 68 near Crown. A dry span can lead into a closed approach. |
| Milk north from Parkway | Railhead 13 at 0.55, deck 26 at 1.13 over median rail and Wash 11, river deck 18 at 1.56, dip 11 at 1.85. Climb to 37 at school, then join Crown west uphill. Put the first cattle gates beyond the dip. |
| Ring and stacks | East ring 22 over Wash 12, 19 over river, tie both approaches at ≥17. North arc crosses above Saddle bore in a retained cut near 100 m. Keep the ring profile below 5%, moving the arc west if necessary. At S budget 9 m surface-to-surface per level, separate foundations from flood channels. |
| Saddle and Radio | Saddle rises 59 to 71 over 1.20 km underground, +1%, two-way single lanes, lit solid portals, hard wall and emergency bays. Radio climbs 80 m in 1.6 km then descends 75 m in 1.5 km. Allow signed pullouts before blind bends. |
| Secondary road bore | Cut through Cliff Point's southern nose between north 7.35 and 7.95 on the coast road. Entry 42, crown 48 halfway, exit 45 m. Offer the high villa hairpins over it. No decorative tunnel with daylight through the roof. |

Aim for at least 5.5 m usable road headroom and 7.5 m over freight, after beams and tolerances, plus independent light rail wire and evacuation envelopes. Show real abutments, columns, thickness and parapets. Grade shoulders, junction fans, sidewalks and driveways into adjacent terrain. Use curbs downtown, gravel, fences and ditches in the country, excavated walls on the uphill side, barriers only at dangerous drops and bridges. Let sand, wetland lips, grass, gravel, ruts, trees and slope determine the shortcut. Use inexpensive animated water and foam. Return a submerged player to a verified safe bank position via recovery, never use the ocean as a hidden road wall.

![Flood bands and dry commute](06-water.png)

### Screen for #91

The atlas fits a broad elevation field to control points. For each water level it grows a four-neighbour mask from river cells over terrain at or below that level on a **25 m grid**, limited to the study rectangle east 3–12, north 3.2–6.65. Hard edges there are analysis limits. No storm tide, culverts, pumps, levees or fluid dynamics solved. The inland bands overlap elevated roads. Only a hydraulic connection to the **actual travel surface** can close them. Review the bay's low marinas and causeway separately for tide and backflow. Exclude sealed tunnels unless a portal or vent connects.

| Stage | Likely loss | Remaining choices |
|---|---|---|
| +5 m | Shore dip at 4 m, trail and low outfall. Water enters from the estuary. | West, High, Milk and ring. Use 6–5 instead of Shore. |
| +9 m | Wash near S and West approach through Foundry cut. Low ramp tips may strand through traffic. | Leave before S, use High or the eastern ring. Milk conditional on drainage. Sign the last safe exits. |
| +13 m | Milk dip, low service yard and siding approaches. Close affected rail blocks too. | Parkway → High → Crown → Finch or Market → work lot. Secondary ring 1 → 2 → Summit → Crown. |

**Grid check.** The three masks contain 8,224 / 14,109 / 21,906 cells, approximately 5.14 / 8.82 / 13.69 km² including channel ground. Sampled terrain first joins at Shore (+5), Wash and West (+9), then Milk and the siding at (5.90, 3.38) (+13). The low siding may flood before the elevated through line. Test rail service independently.

**Dry route proof obligation.** Home pad 43 → residential link ≥33 → Parkway ≥27 → protected turn ≥27 → High minimum 21 → Crown ≥68 → Finch and Market ≥70 → aisle and bay 72. Reverse via Oak. At +13 the minimum target margin is 8 m. These are design minima, not a pathfinding result. Preserve this chain even with the Director off and one garage full. During implementation attach basin, sill, drainage path, surface height and portal tags to all approaches, turns, tracks, parking and doors. Test each stage in an offline closure graph both ways including driveways, usable turns and a legal finish. Later #91 uses depth, vehicle tolerance and reopening hysteresis, updates NPCs and truthful GPS, excludes isolated depressions and protects the last safe way out.

## 6 • Two railways, two kinds of delay

![Rail alignments and gates](05-rail.png)

**Metro.** Double track from Airport via Hotels, Arena and Crown. Blue continues to East, Milk Median and Summit. Green takes the separated branch via Oaks to Bowl. Nine distinct stops. Test 6-minute headways per branch, offset 3 minutes on the trunk, 12–25 s dwell. Begin with existing short trains and allow platforms for pairs. Reserve terminal crossovers and pocket tracks. The airport tunnel surfaces near north 2.24 before Hotels, crossing the hotel service street at grade. Bridge freight and river, enter the bluff at north 5.45, put the two downtown platforms about 15 m below grade and take Blue down toward the valley through a separate portal near (7.07, 5.14). Target ≤4% sustained rail grades. Green emerges before the Oaks local crossing at (5.18, 7.50). Add a protected hotel service crossing after the portal with a road alternative via West. Separate all other trunk road conflicts.

Split Wash carriageways for roughly 1.74 km between east 7.70 and 9.44. Reserve a 22 m median at Milk, narrower on plain track. Keep independent crash separation, drainage, maintenance walk and accessible island platform with lifts and stairs to the bridge. Target railheads 11–12 m here, deck 26. Dive or fly clear of the carriageway at each end before realigning the lanes. Conceal an east turnback beyond the tunnel curve. If C's distributor infringes, shorten the eastern end of median running before reducing rail clearance.

**Iron Line.** Two continuous independent through tracks south gate → Foundry → east gate, with a separate 850 m industrial reception siding and short dock spurs. Railhead 13 m at West and Milk, aim for ≤1.5% freight grade. Reserve gentle transition curves through the southwest bend, with the Perimeter above the line. Five public road gates on the main line. High, Spine, the ring, Parkway and airport feeders pass above or below. At the first warning a driver can turn onto Parkway for High. After committing to the fenced gate lane there is a real cost to waiting. Keep the downstream box clear for the longest legal truck.

![Detailed rail-road crossings and local bypasses](14-crossings.png)

### Protected road crossings

Five freight and four metro gates. F1, F2, F4, L3 and L4 add useful crossings beyond the earlier West, Milk, hotel and Oaks concepts. The map script checks horizontal intersections. Each gate needs a common finished grade, rail-fastener and wheel sweep, full approach sight, independent stop lines and downstream clearance. Keep other road conflicts separated, including the added neighborhood streets.

| Gate • km east, north | Demand caught | Grade-separated way around |
|---|---|---|
| F1 Beach Road • 2.85, 2.02 | Strand parking and hotel shifts heading inland | Head north to Parkway over the southwest rail bend, then Layover |
| F2 Dock Lane • 4.12, 3.55 | West yard deliveries and coastal service trips | Take 6 and the ring to Wash, or cross the railway farther east on High |
| F3 West • 5.07, 3.55 | Airport, downtown and southern freight staff | Spine via 11 and 9, or High |
| F4 Produce • 7.98, 3.55 | Cold stores and Cartwheel receiving, with through access to Yard Road | Cross on High and double back along the yard connector, leaving the viaduct by a separated slip |
| F5 Milk • 8.80, 3.55 | Rural commutes, school and dairy trips | Parkway to High before joining the gate lane |
| L1 Hotel Street • 4.66, 2.96 | Staff, pickup loops and beach hotel traffic | Southern hotel distributor over the airport bore, then West |
| L2 School • 5.18, 7.50 | Oaks homes and campus traffic toward West | Lower collector over the Green tunnel at north 7.19 |
| L3 Station • 5.30, 7.98 | Upper Oaks, station pickup and westbound neighborhood traffic | Lower collector or north approach via 4 |
| L4 Orchard • 9.56, 6.24 | Dairy to Summit offices, east hillside and pass | Crown reaches the west forecourt without crossing the tracks. Carry the pass connector over the station throat. |

The L1 bypass uses the existing airport access road south of north 2.24 and signed links from the hotel street on both sides. Keep the Green portal near north 7.31 so the lower collector remains overhead. At High, provide short local access ramps **outside** the freight box to connect the raised road to Yard Road. If they do not fit, move that junction north along the deck and return by a parallel road. Never model a turn directly between stacked links.

**Make a detour a decision.** A long train may cover F2 and F3 in sequence or hold F4 and F5 in the same trip. Send forecasts for each gate, including tail clearance and any opposing arrival. Reject a tempting detour to another gate about to close. For L2 and L3 use separate detection and warning zones. Never connect independent gates to one corridor-wide timer. Protect short-block storage by withholding entry until the far side fits the entire vehicle. Test independent openings, overlapping warnings, alternating trains, backed-up receivers, trailer clearance and eventual drain on every road in both directions.

**Service rule.** Start freight at the existing 320–600 m lengths and 420 s nominal headway, stress with 750 m opposing trains and offset arrivals. A 600 m train at 12 m/s alone takes 50 s plus warning and release. A second nose 40 s later can extend the passage past 90 s. Reserve entry from real offstage blocks, hidden pockets or sidings with physical distance, braking, headway and sight checks. No spawning on the visible approach. Union all track warning, occupancy and tail-clear intervals per crossing. One gate owner per protected road box, multiple claims. Raise only after **both** clear and a safe reopen window exists. Hold new dispatch upstream to create a discharge window, never lift under a train. If a vehicle fouls the box, stop approaching trains before commitment. Preserve manual precedence, cancellation of pending orders, physical completion after disable, and forecast the combined wait to players and NPCs.


## 7 • Can the city make you late by itself?

![Morning demand and gameplay sites](07-demand.png)

Treat every value here as a falsifiable starting hypothesis. **First test with all Director powers disabled.** Retain the three HUD choices. The design succeeds when different real queues make each one a rational first choice.

### Time budget for the opening commute

Measure from driveway to the W district marker, then add shared final turns, approach and parking. Map lengths are sums of plate 07 sampled centrelines, before ramp arcs, lane changes and individual driveways. Allow ±10% design movement. Time arithmetic uses effective rolling speed, not posted limits. For comparability reserve **65 s** for the final block and parking in each estimate. A full lot can cost far more.

| Policy | How to drive it | km / controlling climb | Rolling assumption | Light finish | Ordinary peak example |
|---|---|---|---|---|---|
| A Freeway | East to 1, C west, S north, 9, Crown | 9.32 / 6% | 7.17 km at 80 + 2.15 at 35 km/h ≈ 544 s | 609 s | +165 s weave and freight queue = **774 s** |
| B Arterial | Parkway west, High north, Crown west | 8.05 / 3.36% north approach | 8.05 at 47 ≈ 617 s | 682 s | +75 s turns and platoons = **757 s** |
| C Backroads | Milk gate, bridge, dairy bends, school, Crown | 8.17 / target ≤5% | 8.17 at 44 ≈ 669 s | 734 s | +55 s train and turns = **789 s** |

An uncongested morning favours A. Two missed cycles on High and an extra minute on the climb would put C ahead in this example. A double freight hold can reverse that before a cow moves. Relative to A, B needs about 73 s of net delay advantage, C about 125 s. C needs only 52 s over B. The current clock can be logged as a historical comparison. None of these examples selects the opening deadline. No scripted delay, permanent closure or route-specific speed modifier should produce those figures. If every road loses to A, first inspect actual ramp speed, trip distribution and measured turn delay. If all routes stall at one shared link, inspect discharge and access geometry. A trip taking longer than a sample countdown is not by itself a network defect.

**Leave campaign difficulty open.** Treat Juniper → Crown as a reference drive, with a movable starting address, shift time, warmup, departure distribution, parking occupancy, optional Director intensity, time budget and assistance in the later level configuration. Capture untimed door-to-bay p10, median and p90, incidents, choices and failed finishes for first-time and familiar drivers separately. Test several deadlines against the same traces, then playtest their effect on actual behavior. Select an opening route, clock and desired win rate in #76/#96 after human review. Preserve unforced traffic, predictable discharge and believable alternatives at every difficulty.

**Expected demand.** Begin with 1,500 scheduled person-car departures over a 30-minute simulated AM window, centre-weighted, then reverse by dwell distribution in the evening. This is a cohort inside the population, never an extra spawn quota. The rest includes already moving trips, return legs, visitors, trade, rail access and gateway traffic. Reserve workplace spaces before releasing scheduled trips or expose a queue or diversion. Use the following OD seed in vehicles. Do not model homes by spawning at a district centroid.

| From → to | Crown | Summit | Foundry / airfield | Retail / civic / other | Total |
|---|---:|---:|---:|---:|---:|
| Juniper | 320 | 185 | 100 | 95 | 700 |
| Oaks | 175 | 110 | 85 | 80 | 450 |
| Cliff / Summit homes | 65 | 35 | 27 | 33 | 160 |
| Gateways | 65 | 40 | 65 | 20 | 190 |
| **Total** | **625** | **370** | **277** | **228** | **1,500** |

That is 50 departures/min on average, 23 from Juniper. If 60% of Juniper's trips leave within ten minutes, that alone is 42/min before through traffic. With a 70/30 split the main access needs almost 30/min, a gap every two seconds. Expect a queue. Retain an actual second exit. Test an initial 55% left-turn preference among store departures by destination, then sweep it. Schedule ordinary venue staff, shopping, clinic, hotel and airport turnover throughout the day. Keep the 1,000-car downtown debug release separate from normal demand. At 10 exits/minute per deck in aggregate across its lanes, five decks take at least 20 minutes to release 1,000. Measure street drain beyond that. Do not claim a five-minute clearance.

**Freight.** Start at 7% of moving freeway vehicles, compare 0/5/10%. Weight yard ↔ airport cargo, farms ↔ cold storage and gates ↔ industry. Test load state and power-to-mass with identical entry speeds on flat and 6% grades. Use tractive force limited by available power, gravity along grade, rolling resistance and braking on descents. Prefer the two rightmost legal lanes, preserve overtaking, trailer off-tracking, wide turns, following and gap needs. Ban infeasible swept turns and low-clearance destinations during route search. No arbitrary slow zone on S.

### Exposure audit for the new network

| Place / ordinary cause | What the player can actually do | Future or existing gameplay hook |
|---|---|---|
| Home / parked neighbour, bin truck, pedestrian | Use second neighborhood outlet or reverse back into the driveway. Keep a ≥150 m eligible collector clear of rail and turn pockets. | Collection, driver personalities, household return, later Trash Day. |
| T–Y / two mainlines feeding three lanes | Commit before the bridge or escape by Spine, West, the opposite ring arc or Marina. No local exit in the cut. | Morning airport and coastal convergence, reversed return wave, prior-decision GPS and a later delivery run. |
| C / freight weave and exit tail | Commit early to the collector, or stay north to 2 and return via Summit. | Patrol, traffic break, stalls and wrong-way eligibility only on qualifying links. |
| S / loaded uphill merge, third lane ends | Move left and accept missing 9, stay west on Wash to 10 before committing, or take High from the start. No shoulder around bridge parapet. | Slow overtake, natural backpressure, truthfully offered detour before the split. |
| Cartwheel / stop-only lefts | Enter from the rear, turn right and recover at the next signal, or wait for a gap. A cut through the dealership meets actual cars. | Honey-Do store → wash → school pickup, demand bias with real trips. |
| Milk / two trains, dairy, walkers | Divert before tracks via High, or after the gate cross the yard road to West. Bypass after the bend costs distance. Two paired cattle sites on separate routes, Milk near (8.75, 5.55) and Dry Creek near (10.6, 1.83). | Herd within 120 m of a gate, deer only outside that radius on rural links. Train orders, school crossing, later farm errands. |
| Crown / missed signal, reversing car and full deck | Loop via the next one-way or seek another bay. An alley offers a legal delivery route if clear. | Parking race, hesitation, permitted signal timing, distraction, pedestrian hold, later evening start. |
| Radio / slow climber, Summit tunnel queue | Choose pass or bore before the portals, pass where visible, try gravel at a cost. | Later fog, breakdown or a hilltop delivery. Do not strand a player in a sealed bore. |
| Lagoon / beach parking and resort check-in | Kite cut-through or longer Shore. Sand, netting and water constrain shortcuts physically. | Market pickup → hotel → golf, future tide and seasonal peak. |

Use the first missed exit, first train warning, garage queue and first empty curb as observations. Log possible encounter, legal activation, approach, visible exposure, escape, actual wait, speed loss and clearance separately. Compare matched off/on before assigning seconds to the Director. An event on a lane behind the player is a miss. A car that reaches work and cannot park is a failed commute.

## 8 • The old city as a control only

![Legacy map with sampled paths and sites](00-baseline.png)

[Route-by-route CSV](routes.csv) · [Historic Windows drives](../sprint-3.5/evidence.md) · [Heavy traffic evidence](../sprint-3.5/density-study.md) · [Physical drive rows](../sprint-3.5/density-drives.csv)

A fresh Release survey of **4570b9f**, world 197, found 307 street records and 238 nodes, 238/238 on both regional reachability counts. Those counts include the gateway convention. They do not establish every legal lane movement. North Fields, Pasture and Ridge Overlook are interior street ends. The cattle paddock lies up the Ridge spur. There is no onward commute through it. The airport was a reserve. Do not transfer any of these sites or coordinates.

Use the simulator's actual player route search from the common first lane with observed traffic after 600 × 0.05 s, configured fleet, no Director. Targets 1k/3k/5k × traffic seeds 197/311/509 × three preferences, plus three no-observation controls. Active counts reached 1,000, 2,999–3,000 and 4,998–4,999. Estimate from PlayerRouting, sample geometry along lanes and connectors with lane-change station transitions. Grades are maximum absolute 100 m rises on the sampled plan, sensitive to connector joins. Bound lane overlap is an opportunity upper bound, not observed delay. Collection count uses the current eligibility predicate. It does not assert dispatch.

| Preference | Approx. distance / grade | ETA range seconds at 1k / 3k / 5k | Opportunity across nine traffic snapshots |
|---|---|---|---|
| Freeway | 7.46–7.48 km / 12.9–13.0% | 461–471 / 513–532 / 577–582 | No gate, walk or herd. Four eligible service lanes. |
| Arterial | 6.84–7.53 km / 6.8% | 576–607 / 587–634 / 622–656 | One light rail, freight in eight of nine, zero or two walks, one deer, four or six service lanes. |
| Backroads | 7.85–7.86 km / 9.2% | 769–785 / 816–849 / 863–895 | One freight, two light, three walks, one deer, five service lanes, zero herd. |

**Physical evidence has a different denominator.** Sprint 3.5's seed 197 scripted Windows off drives at 300 parked at 618.4 s Freeway, 647.0 Arterial and 765.8 Backroads. That low-density script ignored lights. The density study's Freeway runs, confirmed as route 1 by local drive-start logs, followed about 7.50 km. At 3k the three disabled seeds parked at 1,606.1 / 1,375.8 / 1,784.2 s, with a separate 197 repeat of 1,690.8. At 5k all three disabled drives timed out at 1,800 s. Do not average failures away, interpret ETAs as physical times or pool different builds. No physical drives exist for Breakwater. The lesson is to build an alternative **before** a queue and measure completion through parking.

### Reproduction

From this directory copy `Survey.csproj.txt` to `Survey.csproj` and run `dotnet run -c Release --project Survey.csproj` against the pinned baseline (.NET 8 target). The project directly compiles the existing simulation and [read-only survey entry point](survey.cs.txt). Then run `python atlas.py` with NumPy, SciPy and Matplotlib. The ignored survey.json feeds plate 00 and routes.csv. Without it the proposed plates regenerate independently. The [planning script](atlas.py) contains no Unity world generation. Do not run it as a game import. Run Python 3.10+ with `python review.py` after edits to rebuild the offline reader from the Markdown and check local links.


## 9 • How to build it after approval

Keep a single simulation truth across headless and Unity. Roads, grades, stations, parking and even signal aspects have gameplay consequences. A mesh visible from across the river can be unloaded. A train holding a crossing cannot.

### Authoring contract

1. **World manifest.** Versioned declarative inputs for datum, bounds, named basin polygons, profiles, land reservations, water, global corridors, rail blocks and seed streams. Author districts as separate files with boundary ports specifying position, tangent, elevation, crossfall, lane and track roles, travel direction and pedestrian links. Global corridors own their right of way across districts. Neighboring tiles consume identical seam samples. Geography remains fixed across ordinary campaign seeds.
2. **Reusable kits.** Cross sections, lane rules, intersection and interchange templates, signal phases, block frontages, parking floors and aisle patterns, station, platform, farm and venue definitions. Parameterize terminal and traffic behavior independently of decoration. Give every entity a stable namespaced key such as crown/finch/south/work-in and a role such as player-final-approach. Reject duplicate owners and unresolved ports. Avoid deriving identity from list order, tile load order or proximity.
3. **Compile in dependency order.** Natural heightfield and catchments → reserved corridors and vertical alignments → cuts, fills, decks and bore volumes → junctions, lane connectors, markings and conflicts → rail and gate bindings → destination doors, aisles, bays and walks → parcel solids and scenery. Iterate on collisions before a bake is accepted. Surface queries return ordered layers, normals and supporting structure, with holes at portals. A single height at X/Z cannot represent the stack.
4. **Incremental builds.** Fingerprint normalized inputs and compiler version, record dependencies on adjacent seams, shared corridors, drainage and traffic controls. Rebuild the edited district plus affected neighbors and indices. Rebuild global connectivity in stable key order. Compare clean versus incremental graph, geometry and binding hashes. A frontage edit must leave unrelated geography and random streams unchanged.
5. **Publish a read-only world package locally.** Stable IDs plus dense indices, graph version, collision tiles, visibility proxies, spawn and recovery sites, route fixtures and a human-readable unresolved-binding report. Bake from the same sources in TrafficBench and Unity. Save replays against the package hash. Keep the previous package selectable for old recordings. Never reinterpret old integers in a new world.

### Migration ledger

| Existing seam | Reuse and change | Required evidence |
|---|---|---|
| Assets/Simulation/RegionalLayout.cs, RegionalTerrain.cs, City.cs | Freeze City.FreewayRevolution as the control. Its terrain presence flag currently implies legacy rail and crossings. Give the new package explicit capabilities and builders. Reuse street sampling and City.Bake stages selectively. Replace square limits, ellipse land use, named regional junction assumptions and hard-wired reserve coordinates. | New package bakes without calling the legacy geography factory. Baseline fixture still loads. Duplicate and missing port failures identify the source file. |
| Assets/Gameplay/WorldDefinition.cs, CityGeometry.cs, StreetGeometry.cs, StreetStructures.cs, StreetFrontage.cs, FarmLayout.cs | Version 1 captures junctions and basic streets, insufficient for layered lanes and rail. Keep v1 reader, add package reference/version. Drive meshes, props, physical edges, lot pads and signs from baked profiles. Replace coordinate filters and StreetWorks name lookups with roles. | Support, clearance and collision sweeps at seams, portal lips, driveway edges, cut slopes and deck sides. No continuous rails sealing urban roads. |
| RoadNetwork.cs, RegionalTrips, FreewayFlow, SurfaceFlow, Signals | Retain legal movements, lane changes, feeder lanes, conflict tests and 100 m proximity index. Replace singleton StackTransfer, Ravine approaches, lane-port sets and exceptional diamonds with many typed junction records. Index by vertical layer too. Allow two signed routes to share one set of lane and occupancy IDs. Support five-wide mainlines, successive drops and a directional fork without converting an approach into an onramp. | All gates and ordinary OD pairs can enter and leave legally including heavy sweeps, lane drops, roundabouts and added lanes. Check pedestrian conflicts, amber, all-red and right-on-red. |
| Traffic.cs, Fleet, Collection, Demand, Workplace.cs and ParkingPower | Reuse 20 Hz simulation, drivers, trips, occupancy, reservation, displacement, physical search and finish checks. Separate local parking coordinates by facility and floor. Replace unconditional Active below Target refill for this world. Bind service stops, police, motorcycles, personalities and freight to compatible links. | No duplicate or vanished IDs after dwell, displacement, restart, schedule change, service completion or blocked exit. Check player race and reverse dwell. |
| CrossingLayout, TrafficCrossings, CrossingActors and FarmSurfaces | Replace WestFarm-specific selection with a list of paired gates, graded drives and tagged rural cover. Reuse 120 m radius, committed actor completion, pedestrian signal bindings, braking eligibility and site diagnostics. | No cattle outside catchments or deer inside. Validate simultaneous sites, player bypass and disable mid-crossing. |
| RailLayout, RailService, RailOrders, TrafficRail and Gameplay/Railway | Replace light/freight boolean geometry, AtZ assumptions, fixed stations, passing station and single gate TrainId ownership with network → track → directional block paths, claim sets and route-specific forecasts. Preserve physics and existing orders on the traffic clock. | Opposing overlap, fouled box, turning train, rail power cancellation, no visible dispatch, replay and GPS waiting forecast. |
| PlayerRouting, Navigation, RouteGuidance, RouteOffers, NavigationRecovery, TrafficReporting | Keep forward-only connector matching, lane-change lead, observed cost, reroute acceptance/revalidation, cooldown and all three buttons. Replace Work-only termination with a destination approach and optional local aisle guidance. Filter stacked lanes by level and heading. | Identical actual/reported observations with Director off. Preserve deceptive provider isolation, recovery after missed turns and continued clock until parking. |
| DirectorSuite, CommuteSensor, Corridor, TrafficBridge, diagnostics and tests | Preserve registrations, targeting, F3/F9, Solo, Trigger Now, pending and active powers, cooldowns, budgets, encounter logging and visit menus. Replace magic coordinates, lane IDs, observer traces, scene starts, minimap bounds and debug visits with named test paths per package. | Inventory every power with at least one eligible and one rejected case. Replay old logs only on old hash. Fresh paired probes compare simulation, guidance and decisions. No silent missing targets. |

**Population ledger.** Each vehicle ID has exactly one physical owner at a time. Count parked including blocked, active road including queued, active parking manoeuvre, service/freight if separately owned, and external holding disjointly. Vehicle kind is a tag, never an extra count. A reservation or pending trip references the existing car. Gate arrivals debit an external pool, departures credit it only at valid hidden boundaries. Initial fill is a saved, collision-checked state. A parked identity sleeps at the real transform, occupying the same bay. Reactivate at that transform before collision relevance. Keep an obstructing displaced car until physically resolved. Log conservation per tick, outstanding requests, active count, scheduled vs realized departures and free spaces. A scheduling cap queues requests. Parking does not mint replacement drivers.

### Performance and scale

The existing local 3k disabled drive log (farm-drive-3000-0) reported 65.2 km surface, 24.4 km freeway, 40,308 world objects, 763 ms layout and 21,279 ms static construction on that build. A single startup is a warning, not a performance distribution. The new through motorways alone total about 46.46 centreline km before ramps, counting the Narrows once. The route density denominator is **active lane-km by corridor**, not land area. Measure actual lane-km and daily throughput as districts enter. Preserve concentrated departure fronts and quiet road segments rather than uniformly filling every lane.

- Partition 12 × 10 into 48 × 40 logical 250 m cells, 1,920 potential tiles. Sparse ocean and upland tiles get low-cost proxies. Start with a 500 m full collision and detail bubble, preload the next 750 m along velocity and alternate exits, retain silhouettes and bridge decks to the horizon. These are tuning values. Cover braking distance, camera lines, high-speed shortcuts, rail tails, teleports for debug and reversed travel before unloading a collider.
- Bake static batches and shared materials, instance repeated frontage, parked bodies and street furniture. Keep a compact collision shell and spatial index. Pool pedestrians and movable props locally. Do not let parked geometry, a visible train or an obstacle pop into a path. Never let camera culling change simulation outcomes.
- Keep lane occupancy, trains, gates, reservations and active drivers globally authoritative initially. Use district portal lower bounds and cached legal path candidates by vehicle class with current local delays, explicit invalidation on closures. Profile route churn and pair tests before any distant simulation approximation. If necessary, trial deterministic batched evaluation against the full reference. Reject changes to observed priority, queues, collisions or hashes. Stagger presentation work only.
- Benchmark empty, one complete commute slice, ring plus major destinations, then full city, on identical hardware/settings at 2564 × 990 when feasible. Record package size, cold and warm build/load, changed-tile rebuild time, peak RAM/VRAM, draw calls, object counts, GC, p50/p95/p99 CPU/GPU frame, 50 ms tick cost, path latency, missed ticks, streaming stalls and active/moving/parked counts separately. Include camera spins from Radio, airport loop, stack, tunnel exit, five decks releasing together and cold high-speed district seams.
- Proposed review targets at 3k are p95 frame ≤16.7 ms, p99 ≤33.3 ms and p95 simulation step ≤10 ms on the owner's reference PC. At all three densities require sustained real time with no accumulating tick debt. Compare with same-session legacy control and disclose any miss. Area, timings and current evidence do not establish this budget. Reduce decoration and rebuild cost before removing destinations or lowering traffic.

### Required 3,000 / 5,000 / 10,000 active validation

**3k light, 5k normal and 10k heavy are required.** Use the same hardware, build, camera circuit, world hash and fleet mix at all three densities. Intermediate and smaller counts are diagnostic only. Count moving and traffic-queued drivers, including service and freight. A tractor and its trailer count once. Exclude parked inventory, reservations, unlaunched trips, off-map holding and inactive proxies. Report moving, queued, parking and parked separately. A target field set to 10,000 does not establish a 10k run.

Seed legal occupied lanes with collision and headway checks out of view before play, then run normal lifecycle and real gateway demand with Director off. Do not refill a driver just because a car parked. Attempt the same three seeds, a 600-tick warmup, at least ten simulated minutes of peak observation and a release/drain phase. Run headless first, then Windows if stable. Log peak, median, time at or above 10k, achieved real-time factor, p95/p99 tick and frame, memory, GC, spawn rejection, route-search and lane-change work, gate and Narrows throughput, unresolved queues and simulation errors. Compare against matched 5k. Distinguish CPU saturation from full road storage or demand shortage. Stop safely on resource exhaustion or runaway debt and report the highest achieved population and limiting subsystem. Every target requires sustained real time, stable behavior, deterministic replay and acceptable Windows performance. A failure at 10k blocks acceptance. Diagnose and report the limiting subsystem and hardware before proposing any change. Never silently lower the population.

## 10 • Delivery order and ticket changes

[Parent #97](https://github.com/danielwatsongt/traffic-game/issues/97) and [approval #98](https://github.com/danielwatsongt/traffic-game/issues/98) govern this draft. Read the child bodies and scheduling amendments together. No issue edits proposed here have been applied.

| Order after gate | Scope and owning tickets | Exit evidence |
|---|---|---|
| 0 now | #98 map, gameplay audit, owner review | Explicit sign-off or revisions. No execution branch yet. |
| 1 | New authoring and regression task, #99 massifs and through passes, #100 river, structures and terrain | Freeze baseline suite. Verify the old seed 197 issue at junction 200, X −1848.330 Y 117.825 Z 1673.743 on its own fixture. Retire the unsupported turnaround in the new world. Record old defect separately. Prove portal, river and seam support. |
| 2 | Amend #97/#100 for ring, Wash, Spine, stack and Narrows. Reserve the full approach fans and bypass pair before lots. #94 priority and #95 one-way. Start #105 shared lifecycle, #110 vehicle envelope and new signal/rail work early. | Build Juniper → High and C/S → Crown, one working lot, climb, temporary valid through gates, freight crossing and legal bailout. Hand off first playable Windows executable immediately, keep it intact and use separate build directories thereafter. Check fit before extending. |
| 3 | #102 Crown, #105 decks, #106 driveway, #107 curb, #109 seeded parking attempts, #108 waves. Complete loop, Narrows, office pole, local networks and all nine crossing reservations. | Physical arrivals, floor transitions, mis-parks, curb clearance, reservation loss, full diversion, no starvation and matched departure stress. Coordinate #50 and #51 traits. |
| 4 | #101 farms, #99 pass and terrain completion, heavy and light rail, coast and civic destinations, #104 airport, physical portions of #47 and #48, complete #110 routing and load model. | Both ring directions, both Narrows peak waves, all nine gates, all galleries and alternative routes, ordinary parking and demand from multiple districts, truck turns, all rail powers, paired cattle gates and completed dry routes. |
| 5 last | #103 integrated migration after every selected child | Zero stale bindings, functional visits, evidence and maps updated, matched validation, owner Windows QA and review. Report failures explicitly. Keep #81 open. |

### Differences to resolve in GitHub after approval

- **#97 / #98.** Supersede the fixed 10 km reading with this justified rectangle. Replace the old alignment audit as a design constraint with a compact regression comparison per owner. Keep before/after evidence, even though the worlds have no shared geography. Keep beltway and climb within the epic as requested by #110. Include the two-mainline convergence and signed split, both peak directions and a no-Director discharge comparison in #100/#103. Add the five freight and four metro gates to the rail tickets, local street networks to #94/#106–108, and the required 10k validation to #103.
- **#102 versus #47 / #48.** The older reservation-only text is obsolete. Deliver usable airport and venues now. Keep #47 and #48 open for #45/#46 scheduled crowds, simultaneous events and clearance. Do not close them through the world PR. #104 includes airside placeholders and full landside behavior.
- **#99 / #100 / #101.** Extend to coastline, island, actual repeated tunnels, elevation-aware supports and river-connected flood metadata. #91 retains weather, flooding effects and closures. Include multiple useful farms with natural as well as directed crossings. No transplant of the old ridge.
- **#94 / #95 / #102 / #105–109.** Add asymmetric angled parking, physical street walls, arterial circles, store left-turn exit, apartment pulses and garage-local guidance. Keep variable indicators, full stops, physical retries and player freedom. Add manifests for delivery, pickups and head-in or reverse parking where legal.
- **Recommended new acceptance tickets** under #97 before #103 include (a) deterministic district compiler, versioned bindings and streaming benchmarks, (b) movement-driven US signals, lane signage and approach audit, (c) branching metro, median and hidden staging, (d) double-track freight gate arbitration and forecast parity, (e) bay, civic layouts, walking network and off-road physical behavior, (f) suburban job pole, retail and priority-exit stress. Each owns its corresponding exit tests above. No numbers assumed.
- **#96 / #81 / #76.** Capture truthful ETA, actual savings and physical exposure now. Keep current controls, defer automatic fastest selection, offer mix, campaign narrative and balancing. No new truck powers required. Final art, detailed business behavior, weather and damage remain subsequent work.


## 11 • Acceptance plan and owner decisions

**Run the following after authorization.** Start with existing TrafficBench world, infrastructure, layout, corridor, intersection, signal, queue, fleet, wrong-way, roadblock, rail service and power checks. Keep both the legacy harness and a named new-world suite. Update Tools/Validate.ps1, ValidateDrive.ps1 and ValidateRegionalMovements.ps1 fixtures alongside scene tests. Report actual tool output independently of manual QA.

1. **Topology and support.** Automated directed reachability from every household and gate to every permitted destination and back. Test each level, legal turn, circulator exit, missed ramp and blocked alternative. Sweep car, motorcycle, service truck and articulated footprints and wheel support through corners, curbs, shoulders, cul-de-sacs, approaches, sidewalk edges, garage transitions and tunnel roofs. Check no unsupported gaps, terrain penetration or overlapping occupied decks. Test all three dry closure masks.
2. **Flow.** Freeze package and driving policy. At 3k light, 5k normal and 10k heavy initial active targets, use traffic seeds 197, 311, 509, 600-tick warmup and a repeat. Keep parked inventory and warmup configuration explicit. Test all preferences plus human free choice. Record each checkpoint, route, grade, lane changes, queue metres, wait distribution, missed cycles, gate duration, spills, escapes, lot arrival, park time, timeout or recovery. Stop releasing peak demand and prove queued vehicles advance and drain. Investigate any lead with no progress through three feasible service opportunities. Unsafe gaps never count.
3. **Gameplay.** Seek at least one reproducible ordinary win per family across plausible OD mixes and warmups, no forced showcase. Compare Director disabled, enabled at zero, 50 and 100 with matched inputs, plus Solo powers. Verify disable clears pending actions and preserves committed bodies. Include truthful versus reported costs, acceptance, rejected offers, expired targeting, camera visibility and actual time difference. Do not use fixed-pose timing as a physical drive. Preserve genuine losses. Require legal completion and queue recovery at ordinary demand. Report travel-time distributions without an opening-level time or win-rate gate.
4. **Stress.** Start 1,000 garage departures over five minutes, then stagger over 30. Repeat residential departures and evening returns, blocked driveways, full garage, trailer sweeps, dense circle, simultaneous opposing trains, occupied crossings, disabled service, water recovery and destination-level GPS. Reuse 7,200 s rail stress. Run 3k/5k/10k endurance for at least one simulated hour per density plus peak drain. Save hashes, occupancy and queue curves before and after reset, incremental bake and full rebuild. Report peak memory and unresolved jams.
5. **Windows.** Run EditMode, PlayMode, deterministic replay, headless/player parity and matched drives. Provide executable paths, settings, performance captures, seed cards and named visit locations. Owner drives both ring arcs, every Narrows approach-to-fork combination, cliff shortcuts, afternoon return, high bridge, crowded garage, farm and double train. Keep earlier regression builds. Before merge require owner QA and a ready-for-review PR with owning issue closure language only for completed scope.

### Approval requested

| Decision | Recommendation | What would change the plan |
|---|---|---|
| Geography and identity | Breakwater, 12 × 10, western lagoon and two shelves, Juniper to Crown. | If the default commute should be shorter, move the starting household west within Juniper before shrinking the map. |
| Road spend | Complete 24.64 km ring with the 2.84 km Narrows, clover, four-level stack, full climb, two road bores and three competitive commute paths. | If distributors fail fit, consolidate local exits first. If opposite ring journeys are uncompetitive, rebalance access around 3 and 7. |
| Depth versus breadth | Approve ordinary functional destinations and all six proposed ticket groups with a playable slice first. | If capacity is limited, reduce façade and prop variants first. Explicitly rescope with the owner before deferring an approved facility or either rail system. |
| Difficulty and performance | Support 3k light, 5k normal and 10k heavy. Leave the opening trip, time and difficulty configurable. | Confirm reference hardware. Campaign playtests will set the late-run rate. The old 5k failures show why peak demand cannot be accepted on ETA alone. |
| Parking and rail scale | 1,240 downtown garage bays, capped ordinary venue parking, double-track metro and freight with staged dispatch. | Verify net capacities, terminal clearances and grade curves before locking parcels. Event mode will need modal share and satellite inventory. |

**Approved.** Owner approved V2 and authorized construction with the express and density amendments in this document. Owner QA and approval are still required before merging.
