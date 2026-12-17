# Breakwater freeway and freight validation

17 December 2026 · #94, #100, #103, #110, #117 · construction checkpoint e6756d7 · 404 nodes and 1,356 lanes. These are Release-mode headless probes, seed 197. The [city matrix](active-matrix.md) and [execution log](execution.md) track broader endurance, rendering and Windows QA.

## Reproduce

```powershell
dotnet build Tools/TrafficBench -c Release
$bench = "Tools/TrafficBench/bin/Release/net8.0/TrafficBench.dll"
dotnet $bench --breakwater --breakwater-freeways
foreach ($density in 3000,5000,10000) {
    dotnet $bench --breakwater --freight-checks --density $density --seconds 180
}
```

The freeway check tests both directions of the shared mainline, both ramp paths at Juniper, added lanes at Crown, all four S flyovers and C loops, and express routing. It also checks every freeway port for trapped or unreachable lanes and screens 27,740 road samples against unrelated decks at a 7.5 m vertical threshold. Shared junctions, tyre support, collision meshes, signs and painted noses require separate in-engine checks.

## Narrows demand and discharge

The Perimeter and Wash approach the south end on 2 + 3 through lanes. Coast and the Perimeter approach the north on 2 + 3. Each direction drops a lane at 600 and 1,180 m, then adds lanes at 1,960 and 2,430 m. The pair of south-east bypasses at T stays clear of the shared route. The ring remains continuous in both directions. C has separate two-lane distributor roads. B, N and S use directional ramps, with grade-separated left turns. Most local services use four ramps at a single signal. The production geometry varies from some conceptual local ramp sketches in the atlas.

The pulse fixture starts ordinary cars at 10 m/s on all five independent incoming lanes. The 60- and 170-car tests use 14 m centre spacing. Drivers alternate their requested outgoing branch. No Director, artificial hold, blocked lane, speed override after launch or injected incident. The queue metric counts vehicles below 5 m/s only on the shared segment. The interval runs from the first to last tick with five or more such vehicles and may contain gaps.

| Direction | In / discharged | Peak slow | First to last queue observation | Last car past fork | Missed desired branch |
|---|---:|---:|---|---:|---:|
| North | 5 / 5 | 0 | none | 133.2 s | 1 |
| North | 60 / 60 | 0 | none | 195.2 s | 9 |
| North | 170 / 170 | 25 at 113.2 s | 84.6 to 174.1 s | 279.2 s | 37 |
| South | 5 / 5 | 0 | none | 132.2 s | 0 |
| South | 60 / 60 | 0 | none | 186.9 s | 7 |
| South | 170 / 170 | 29 at 111.3 s | 78.8 to 177.6 s | 276.0 s | 28 |

Both heavy pulses must develop a queue, recover and send vehicles down both legal branches. **Destination fidelity still needs attention.** Under heavy pressure 22% northbound and 16% southbound took a different legal fork from the one requested. This check ends at the first lane beyond the fork. It cannot certify eventual arrival at the intended destination or bound downstream detour times. The dedicated pulse isolates the geometry. Citywide peak-hour route demand, long waits and downstream spillback remain separate tests.

## Express commitment

Northbound Spine has one untolled leftmost lane, 4,759 m between its lane mouths, with no intermediate connectors or lane changes. It bypasses B, 11 and S and feeds back into the median before Exit 9 Crown. The optional direct express transfer was omitted to keep the first commitment unambiguous. Ordinary vehicles can choose it. Articulated freight stays on general lanes. A destination and travel-time test verifies a route from the south gateway to the financial district chooses express, then diverts when its cost rises by 300 seconds.

The paired driver test starts 120 m before the decision and ends on the first lane beyond the rejoin. Times are simulated seconds.

| Controlled condition | General lanes | Express |
|---|---:|---:|
| Unobstructed | 204.9 | 194.4 |
| One leader at 60% desired speed on express | 204.9 | 302.0 |
| Same dense release on general lanes, initially 3 m/s at 13 m spacing | 468.5 | 194.7 |

The 273.8-second saving is possible in this deliberately saturated fixture. Ambient traffic may yield a much smaller saving or a loss. A separate Director check uses an existing moving leader 195 m ahead of a committed driver. A stall and a single-vehicle rolling restriction each lasted 8 seconds. The leader recovered to 19.0 and 20.4 m/s respectively after a further 9 seconds. Empty-road proposals and two-car cross-barrier blocks were rejected. The scripted actor setup tests effects and release independently of automatic Director selection probability, demand balancing or player reactions.

GPS checked the committed lane, Crown rejoin, missed east fork and routes to 71 parking entrances and 81 named places. In a regular Windows run, open F3, choose Garage, Lot or Place, step through names and select Route. Clear to work restores the original destination. Only the work finish ends the commute. Check an intermediate destination before and after the barrier, the first safe re-entry to ordinary lanes and the Crown West added lane. Assess sign legibility, physical barrier ends and recovery after an actual player mistake in Windows.

## Juniper morning release

A headless comparison started with 3,000 vehicles and scheduled parking, 600 warm-up ticks, no Director or player body. At +700 s the earlier 402-node network had 36 cars on Outer, 20 on westbound Juniper 3 before School and 23 on School. It continued to discharge slowly. A second lane at the same School approach shortened queue storage and worsened throughput. The adopted 404-node layout instead adds a separate signalized Juniper Gate one block west of the elementary school and a southbound slip into the existing Perimeter ramp. School and Milk share a protected signal on the trunk. Northbound departures still use the original signal.

The prototype had 10, 4 and 4 cars respectively at +700 s, with 94 cumulative entries into connectors from each new approach. Juniper Gate still held 21 cars, 16 slow. This was a point-in-time layout experiment before widening the Produce turn envelope. Active traffic grew to 3,357 during scheduled releases. It does not establish a full-trip commute time or a 3,000-vehicle steady-state result.

## Articulated freight

The 17 m rigs have separate tractor and trailer footprints, a shared hitch and grade-dependent available power. A 1,200 m isolated run starting at 24 m/s ended at 25.0 m/s loaded on level ground, 12.3 loaded and 23.6 empty on a 6% climb, and 20.8 loaded on a 6% descent. The freight test samples both bodies every 50 ms against nearby active vehicles. It excludes displaced actors and does not test continuous sub-tick sweeps, static scenery or player physics.

| Active road NPCs at end | Moving freeway heavy share | Heavy samples in right two | Truck connector entries | Freight arrivals | 180 s motion hash |
|---:|---:|---:|---:|---:|---|
| 3,000 | 7.99% | 96.91% | 582 | 37 | 69B6D53F175062E8 |
| 5,000 | 7.98% | 97.53% | 874 | 61 | B66B90947EF0BD4B |
| 10,000 | 8.39% | 98.23% | 1,367 | 88 | 6F7F42D99FA1B992 |

All three 180 s runs reported zero illegal truck turns and zero sampled truck contacts. Peak articulation reached 72.1 degrees and the maximum body-centre step was 1.25 m. A prior overlap between an inbound truck and a turning rig at Produce led to the wider 21 m junction clearance used here. These tests include the initial 30 s fill, mixed ambient traffic and no scheduled parking. Hashes cover truck positions and speeds on this snapshot. Further network and scheduling changes can change them. Longer scheduled runs, on-road passing, full delivery queues and Windows driving beside a trailer still need independent review.
