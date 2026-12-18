# Sprint 3.99 QA

**Final handoff** | Breakwater on `sprint-3.99-qa` from `9163250`, through gameplay commit `9a7b737`, including [West drawbridge #138](https://github.com/danielwatsongt/traffic-game/issues/138). Use **Builds/QA16/BeThereInFive.exe** on Windows. Earlier build paths below are historical. See the [comparison baseline](sprint-3.99/breakwater-baseline.md) for the preserved world, demand settings, replay and map export. The owner authorized merge after validation. Density and connectivity changes are reserved for a separate experimental sprint.

## 2026-12-17 | Branch setup

Created the traffic-game worktree on `sprint-3.99-qa` and verified that HEAD matches freshly fetched `origin/main` at `9163250` (PR #137). The checkout was clean before this report. No issue assigned, commits made, tests run, benchmarks collected or builds produced. Human playtesting is pending. Next step is to reproduce the first reported problem.

Session `01a28678-a2db-7f61-be22-558bee914539` | GPT-6 | codex-cli 0.178.0
Reasoning effort, elapsed time, token counts and account limits unavailable at setup.

## 2026-12-17 | Spawn to Airport QA

On `sprint-3.99-qa` from `9163250`, no issue assigned or commits made. Reproduced with Breakwater world and traffic seed 197. QA01 and QA02 are separate Windows builds under `Builds`, each with `BeThereInFive.exe`. QA02 narrows the westbound Exit 7 off-ramp shoulders from 1.6 to 1.1 m. No changes to the through lane count.

- Water Tower and citywide residential parking. The initial audit found 17 conflicting assignments among 157 driveway sites. Removed households allocated to 10 apartment courts and seven civic sites. This changes the deterministic household schedule. Each remaining driveway ends at its own garage and begins beyond the road and curb parking strip.
- Juniper south slip now meets graded grass on both sides. The join follows both simulated paths to their common exit. Elevated junctions retain road mouth corners so the guardrail can close the gap between branches.
- Destination dots on both maps with arrows only off screen. The F4 inspector uses the available height and shows the NPC before the GPS controls. The player and nearby traffic cars have paired red brake lamps.
- QA01 passed the street audit and smoke captures at spawn and Exit 8. The Juniper merge was visually checked in check2. All 15 focused Play Mode tests passed covering navigation HUD and player brake lights. QA02 TrafficBench world, freeway (27,977 clearance samples) and curb checks passed on .NET 8. In-game validation and human review continue.

QA02 passed 154 Edit Mode tests. The Windows audit measured 124 clearances on the narrowed Airport exit, 10,966 elevated junction rail samples, 1,906 express rail samples and 194,707 lane and connector support probes with zero failures. Captures confirmed the Exit 8 barrier, grass on both sides of Juniper, lit brake lamps on queued traffic and a clear centered path on Exit 7. Replaying the old shoulder position at Exit 7 starts the car on the new rail.

QA03 replaces the tree at Layover Circle only. Its 50 m basin, three tiers, 48 flowing jets and striped gold cone were checked in a capture from the reported coordinates. Street audit passed.

### Surface intersections

QA04 was an internal trial. Shrinking Crown/Radio conflicted with the Blue Line and a signal pole. QA05 and QA06 preserve that station envelope and adjust the other 15 oversized junctions. Angle conflicts are handled by moving individual road mouths and easing back onto their alignments. Complex signals get dashed guides between parallel through movements on the same boulevard. No changes to reservation policy.

TrafficBench compared the pre-intersection QA03 simulation (f2fac40fb2590760) with the QA05 and QA06 simulation (56500364c201ee4a). Both used Breakwater seed 197, 5,000 ambient vehicles, regular parking schedule, mixed fleet, Director off, 600 warm-up ticks and 600 measured seconds at 20 Hz. The table counts vehicles entering connectors. Stopped time sums vehicle-seconds below 0.25 m/s on incoming lanes including the associated connector. Areas are projected square metres rounded per junction. Arrows show before and after.

| Node | Paved area (m²) | Entries | Stopped vehicle-seconds |
| --- | ---: | ---: | ---: |
| 73 | 9,443 → 1,730 | 320 → 407 | 30,282 → 11,910 |
| 5 | 8,812 → 1,588 | 116 → 188 | 17,979 → 3,467 |
| 45 | 8,777 → 1,589 | 390 → 361 | 1,135 → 37 |
| 8 | 6,995 → 1,532 | 260 → 271 | 33,658 → 24,340 |
| 205 | 6,423 → 1,275 | 119 → 178 | 25,953 → 11,249 |
| 3 | 6,200 → 1,482 | 331 → 338 | 13,556 → 8,031 |
| 2 | 3,834 → 1,599 | 254 → 295 | 8,575 → 5,541 |
| 4 | 3,770 → 1,487 | 196 → 220 | 17,248 → 5,219 |
| 82 | 3,637 → 1,671 | 144 → 137 | 6,170 → 1,825 |
| 93 | 3,293 → 1,235 | 77 → 67 | 143 → 7 |
| 10 | 2,799 → 1,545 | 219 → 243 | 28,575 → 21,628 |
| 0 | 2,559 → 1,250 | 149 → 167 | 35,010 → 24,514 |
| 92 | 2,180 → 1,579 | 96 → 94 | 1,137 → 1,067 |
| 74 | 1,899 → 1,388 | 204 → 242 | 29,736 → 37,256 |
| 1 | 1,353 → 1,004 | 235 → 255 | 5,910 → 3,655 |

Across both runs, connector counts include the entire 600 seconds. The 15 junctions shrank from approximately 71,974 to 21,954 m². Combined entries rose from 3,110 to 3,463 and stopped time fell from 255,068 to 159,748 vehicle-seconds. Citywide completed journeys rose from 3,711 to 3,976. Four sites had fewer entries. Node 74 recorded more total stopped time. Arrivals changed from 4,035 to 4,162, so this run includes the effects of rerouting. It cannot isolate reservation capacity.

QA05 passed TrafficBench world, rail, freeway, curb, guides, priority, matrix and 60 s mixed freight checks. All 246 signal/yield footprints passed the new area check. The largest outside the station is 1,730 m². Local evidence is in Logs/baseFlow, Logs/finalFlow and Logs/final-*.log.


### Signal support follow-up

QA05 passed all 154 Edit Mode tests, but the standalone collision sweep found one pole in the Shore approach at junction 5. QA06 searches back along the verge as well as out from the lane, with an overhead return arm where necessary. The simulation is unchanged. QA03 through QA06 have separate build folders. Avoid QA04 and QA05 for driving.

QA06 is the current player at `Builds/QA06/BeThereInFive.exe`. All 15 focused Play Mode tests passed. Logs/audit8.log reports 191,042 road support checks with zero obstructions and zero unsupported samples, 10,964 elevated junction samples without gaps, 124 Airport clearance checks, 140 driveway houses, 5,415 parking bays and zero audit failures. Logs/shore.png shows the updated Juniper Parkway approach. Human driving and review of the F4 layout are pending. No open approvals, commits, pushes or PR. Next step is further owner QA, with particular attention to the queue at junction 74.

Session metadata from the local Codex runtime through 2026-12-18T00:30:10.077Z (UTC), 1394.0 s elapsed since 2026-12-18T00:06:56.126Z. Cumulative for this thread including branch setup, excluding final reporting. Input 22,808,326 tokens including 22,601,182 cached. Output 40,582 tokens including 4,195 reasoning. Total 22,848,908 tokens. Account weekly usage 61.0% to 62.0%, reset 2026-12-22T18:34:45 UTC. Five-hour snapshot and persistent mode unavailable. Model gpt-6.3-astra, high effort, CLI 0.178.0. No observed model or effort change.

## 2026-12-17 | Shore, Yard and Wash

QA07 put a stop sign and bar on Yard. Both Shore lanes in both directions keep priority. The test queues six vehicles per through lane and repeats both Yard turns with empty and occupied approaches and loaded rigs. QA07 passed all 191,015 support checks. Captures in Logs/shore-through.png and Logs/yard-stop.png.

QA08 is the checkpoint before issue #138. The multilane rule covers actual intersections with at least two lanes in one direction, excluding simple bends and preserving existing controls. West at Yard gained signals. Smaller corners follow road widths and the perimeter needed for competing arms. The original short Yard freight block remains unchanged after the tighter variant admitted a second tractor without room for its trailer.

On the previous geometry, 20 minutes at 5,000 ambient, Breakwater 197, seed 197 and standard parking with Director off gave Exit 10 stopped vehicle-seconds of 51,188 at 48 s, 46,392 at 64 s and 51,556 at 72 s. Kept 64 s, adding eight seconds for each side. The final geometry and timing together reduced West at Wash from 1,400 to 608 square metres and West at Yard from 1,391 to 555. Compared with QA07 at the same demand, entries rose from 441 to 515 at Wash and 399 to 434 at Yard. Total stopped vehicle-seconds dropped from 51,215 to 33,608 and 15,453 to 14,532 respectively. Counts include changed routes. The longest stop at Yard rose from 41.45 to 43.4 s. Logs/yardBefore and Logs/survey64 hold the comparison.

The QA08 player passed 188,334 support checks with no obstructions. All 328 signal heads matched the simulated permissions. Current checkpoint is on sprint-3.99-qa from 9163250, no PR or push requested. The playable copy is Builds/QA08/BeThereInFive.exe. Next is the separately tracked drawbridge and ferry in #138.

The 5,000-vehicle freight sweep on QA08 found contacts at Produce and Ranch. Restoring those turning envelopes surfaced one more contact at Airport. The committed checkpoint also retains the 22 m Terminal setback. The staged-source .NET 8 build passed the 60 s freight sweep with 292 turns, zero illegal movements and zero sampled contacts (Logs/qa-freight-freight.log). The QA08 comparison above predates these clearance changes.

## 2026-12-17 | Corners and West drawbridge #138

Commit b674208 squared 404 corners at 141 junctions. A corner remains open where a geometric intersection of the edges would clip an existing turn. Dock / West / Finch now has signals and square corners. Camera checks are in Logs/corner16.png and Logs/west-yard.png.

[Issue #138](https://github.com/danielwatsongt/traffic-game/issues/138) implements a four-lane 50.2 m two-leaf bascule bridge serving an alternating ferry. The deck is 5 m above river level and the approaches slope down to it. Lights warn, committed vehicles clear, gates lower and lock, both leaves rise and the ferry crosses before the deck reseats. The service holds for occupied or blocked exits and recovery avoids the span. The operating clock runs in simulation ticks with a first warning at 75 seconds including warm-up, then approximately four minutes between trips unless held.

Logs/lift-world.log passed deterministic replay, occupancy interlock, both directions and four queues discharging. The 5,000-vehicle initial probe completed two cycles. QA10 passed 96 physical gate samples, the physical occupancy hold and moving road collider test, and 188,585 support probes (Logs/lift-audit.log). QA09 visuals are in Logs/bridge-road.png and Logs/ferry-side.png. Manual driving remains pending. No push or PR requested. Next are deer and garage corrections.

## 2026-12-17 | Garage circulation and capacity

QA11 used the same survey poses for G5 Dock at the apron, roof and down ramp. See Logs/garage-entry.png, garage-roof.png and garage-ramps.png. Sidewalk triangles stop at each of the ten garage doors, the 3.44 m columns end inside the slab and ramp assignments follow right-hand travel (DOWN at 96 m, UP at 104 m). All five garages have 121 stalls per floor for 2,541 total. The citywide QA11 audit passed 6,718 bays, 768 ramp and 1,168 approach samples. The rear row orientation was corrected after the captures. A wave of 200 departures per building, traffic target 1,000, seed 197, cleared all 1,000 requests in 4,199.6 simulated seconds (Logs/wall.log). Peak backlog was 956, so a large release still takes time.

The owner requested a branch backup. Published sprint-3.99-qa through 2c53fa5 and verified it against origin. No PR requested. Next is the road 143 crossing repro.

## 2026-12-17 | West deer crossing

QA12 reproduced the road 143 crossing on West, 20 m ahead of (-703.278, 49.788, 513.519) at heading 17.20. The earlier terrain-only calculation placed the feet as much as 1.651 m below the sidewalk. Hoof positions now sample the actual collision layers and use the higher of fore, middle and hind contact during bounds. The city audit verified dense cover on both sides of all 31 deer crossings, plus 188,585 road samples, 6,718 bays and 96 bridge gate checks. The street audit reported zero failures.

To replay, use `-breakwater -commute-traffic-seed 197 -commute-density 0 -commute-repro-deer 143 -commute-repro-at 1.78 -commute-teleport -703.278,49.788,513.519,17.20`. This isolates the animal event and pose rather than recreating a 30-minute drive. The replay shows nine deer. See Logs/deer-edge.png, deer-pack.png and deer-far.png. The world check verified both directions, count, speed, spread, simultaneous occupancy and release after the tail clears. Freight, curb, guides, matrix, priority, rail, freeway, world and 154 Edit Mode tests passed. Next is Kevin's seeded trip and final validation.

## 2026-12-17 | Kevin and freeway stalls

QA12 passed all 41 Play Mode tests before the Kevin and stall changes. Downtown has 66 parallel stalls on Ash, Pike, Elm and Market and 18 diagonal stalls on eastbound Market. See Logs/market-curb.png.

Kevin's trip (89ff429) uses an accepted local trip on alternate automatic double-parking days. Seed 197 places him on Tower 231 m from home after 280 test ticks. Seed 193 and an explicit double-park keep him at work. All scenarios checked the single-Kevin invariant. His exact route during play depends on demand.

Stalled drivers (dc9fa54) blink both amber indicators together. Traffic on the affected freeway lane rechecks passing gaps immediately, retaining normal collision, route, player and exit restrictions. The tests check a blocked lane, a gap opening between decision ticks, seven lit and seven unlit ticks, release and rolling restrictions. A blocked or single lane can still require waiting. The previous regional test assumed all animals moved under 7 m/s. It now verifies each actor against its own speed on every tick.

Current Windows build is **Builds/QA13/BeThereInFive.exe**. Passed 155 Edit Mode tests, the incident recovery audit, 188,585 lane and connector support checks, parking, bridge and animal cover audits, plus TrafficBench Breakwater world, freeway, rail, guide, priority, curb, matrix and freight checks and regional fleet and world checks. Manual review remains for the feel of deer jumps, encountering Kevin and passing a stall in live traffic. Local evidence is in Logs/QA13-*. No new PR or merge requested. Continuing QA on sprint-3.99-qa, no outstanding approvals.

Local Codex session metadata 2026-12-18T02:51:36.564Z through 2026-12-18T03:33:13.979Z UTC, 2497.4 seconds, thread 01a28678-a2db-7f61-be22-558bee914539. Model gpt-6.3-astra, effort high, CLI 0.178.0. Increment since the previous turn's final token snapshot, excluding final reporting. Input 66,555,671 tokens including 66,359,460 cached. Output 64,137 including 10,588 reasoning. Total 66,619,808. Weekly account usage 62.0% to 65.0%, reset 2026-12-22T18:34:45 UTC. Five-hour snapshot and persistent mode unavailable.

## 2026-12-17 | Meadowbrook merge

QA14 replaces the solid elevated junction at Meadowbrook / Ranch slip (406) with two approach decks following the zipper paths. It retains full-width lanes, guardrails and a marked taper. Projected pavement dropped from 2,214.1 to 1,138.4 square metres. The old screenshot position was 12.5 m from the nearest path and is now in the opening. The GPS continued matching both approaches and 428 wheel samples passed. Logs/audit14.log recorded 188,585 support tests and 11,012 elevated junction guardrail checks without failures. Logs/meadow-left.png and Logs/meadow-right.png show both approaches. The next task is the Ranch Circle surface and statue.

## 2026-12-17 | Ranch Circle

QA15 fits the raised center to the inner pavement line and blends the outer shoulder into the terrain on all three circles. Ranch Circle has a gull with a 32 m wingspan on a stone plinth. Logs/ranch-edge.png reproduces the reported position and heading, Logs/ranch-portrait.png shows the monument. Logs/audit15.log recorded 1,986 roundabout edge samples and 188,585 road support checks with zero failures. Next are the sidewalk openings and uneven ground alongside the Field parking lots.

## 2026-12-17 | Field parking and final regression

QA16 cuts sidewalk and grass triangles at both doors of every surface lot and garage, including several facilities on one road. Both Field aprons previously began 1.55 m from the lane center where the road edge was 4.5 m away. They now begin at the sampled pavement edge. All 68 lots have six metres of graded grass with collision around exposed slab edges.

Logs/audit16.log passed 41,344 edge probes at 25 and 50 cm beyond the slab (maximum height difference 5.3 cm), 3,942 apron probes at 146 doors, 6,718 bay checks, 1,168 approach checks and 768 ramp samples. Logs/field1.png and Logs/field2.png show the corrected cuts. Parking impact and stalled vehicle recovery audits passed separately. Next is to finish regression and record the current Breakwater world for comparison before merging. No further map or feature changes are planned here.

### Final checks on 9a7b737

- Unity 6000.6.12f1 passed all 155 Edit Mode and 41 Play Mode tests, with no skips. Local XML files are Logs/QA16-edit.xml and Logs/QA16-play.xml.
- QA16 passed 188,585 lane and connector probes, 11,012 junction and 1,906 express barrier samples, 1,986 roundabout edge probes, 428 Meadowbrook wheel checks, 889,600 signal movement checks, both banks of all 31 deer crossings and 96 bridge gate samples. No unsupported or obstructed samples. Workplace arrival passed with one empty stall and with all ten occupied after a departure. See Logs/audit16.log and Logs/QA16-*.log.
- Headless Windows, 120 measured seconds after warm-up, world and traffic seed 197. All 5,000 ambient vehicles were maintained with 61 scheduled vehicles active at the end. Zero unsupported samples, elevation errors, proxy errors or visible removals. This run did not measure rendering frame rate.
- TrafficBench Release, .NET 8, passed Breakwater world, freeways, rail, guides, priority, curb, matrix, freight and flow plus regional world and fleet. The 60-second mixed freight sweep at 5,000 vehicles recorded 284 turns, zero illegal movements and zero sampled contacts. Two 600-second active matrix runs matched at 3,999 journeys. Logs/final contains the local results and atlas. No open validation failures.

### Remaining issues and manual review

Traffic can still queue for minutes. The longest stop reached 259.6 s on the measured replay. Stall bypass requires a safe gap, and large garage waves drain slowly. The tighter intersections retain extra clearance for long freight turns and the Blue Line station. The game and .NET fingerprints differ, so compare within each runtime. These tests do not cover every seed or guarantee a higher throughput at every junction.

For a manual check with seed 197, drive across the Field 1 and Field 2 lot boundaries on Ranch and rejoin the road. Follow the inner and outer edges of Ranch Circle, check the Meadowbrook split, and wait for a ferry on West. Confirm the barrier holds until the span is seated. The surprise timing of deer packs, seeing Kevin in ordinary traffic and the feel of passing a stall remain subjective playtest items. No outstanding owner approvals. Next step is the ready-for-review PR, merge and baseline tag.

Local Codex session metadata 2026-12-18T03:36:39.011Z through 2026-12-18T03:55:52.612Z UTC, 1153.6 seconds, thread 01a28678-a2db-7f61-be22-558bee914539. Model gpt-6.3-astra, effort high, CLI 0.178.0. Increment since the previous turn's final token snapshot, excluding final reporting. Input 17,758,511 tokens including 17,582,887 cached. Output 26,337 including 4,101 reasoning. Total 17,784,848. Weekly account usage 65.0% to 66.0%, reset 2026-12-22T18:34:45 UTC. Five-hour snapshot and persistent mode unavailable.
