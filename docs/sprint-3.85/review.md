# Green Means Go · field notes and validation

> **Current QA build** · [Ranch Circle](endurance/meadowbrook/circle.md) covers the new layout and the matched signal comparison. The [earlier two-hour retest](endurance/retest/README.md) covers the merge, lane change and parking fixes before the owner driving pass.

## Drive it

Use **Builds/Breakwater-West/BeThereInFive.exe** from this worktree. The default is a 2564 × 990 window. Start with Breakwater, traffic seed 197, normal (5,000) and Director off. Repeat on seed 311. For the first comparison, leave the commuter schedule and fleet unchanged.

[Opening commute diagnosis](endurance/meadowbrook/opening.md) covers the previous signal. Schedules are unchanged. From Lark take the second exit at Ranch Circle for Perimeter West. From the east on Ranch, use the right-turn slip. Check the yield and merge from both directions. To try the freight pair, approach two side-by-side freeway vehicles at speed. Use F9, Powers, The Rolling Roadblock, Clear and Solo, then Trigger Now. The Director can also select it automatically. Existing semis can pair with another semi or a car. Staging still creates only ordinary cars. Watch for trailer clearance, release at a required lane change, and a seven-second hold at intensity 100 when conditions allow.

Start at Water Tower and Juniper 3. Drivers should slow and carry on through a clear crossing, wait for conflicting traffic and stay outside a blocked exit. From Juniper take the Perimeter westbound. Look for Meadowbrook traffic joining on your right before Exit 8. At B, the first ramp is Spine South. Continue beyond the flyover for the relocated Spine North sign.

1. Take Crown through High and compare through queues with turn queues. Change lanes after a through green, then deliberately miss a real turn. Check that only the latter needs a new itinerary. Watch turns from the middle lane and the divided section's signs.
2. Follow East south from Pine to Market at 30 km/h. Check whether maintaining the limit earns successive greens. Turn onto a cross street and watch whether pedestrians get clearance. Traffic can still break a wave.
3. Check Milk at the bend near the bridge, an unsigned neighborhood crossing, and a signed stop at Produce. Look for continuous opposing flow on Milk, yielding to actual conflicts, and a genuine stop before entering the priority road.
4. Compare a freeway departure via Exit 4 with a surface alternative. Inspect Airport, Produce and Exit 6 at 10,000. In particular, watch for a truck waiting to move left on Airport with a line of cars behind it.
5. In F3 select G1 Arena. Check the entrance lane and try a second destination. Then enable the Director with F9 for another run. Report the seed, density, road, direction and approximate time for anything implausible.

## Matched city comparison

Simulation ec53aaf → 47aa875. Same default world seed, fleet, schedule, 600-tick warmup, 600 measured seconds at 20 Hz, Director off and no player. The network fingerprint changed with the movement bake. The 1,356 lane IDs and 404 nodes remain comparable. All six final runs held the requested ambient count on all 12,000 ticks, with additional scheduled drivers counted only on the road. Parked, displaced and pending vehicles are excluded. No supply or trip distribution tuning. Identical inputs allow different local arrivals as trips turn over and choose different roads.

| Ambient | Trips, mean before → after | Connector entries | Stopped vehicle-seconds | Queued on permitted signal after 4 s without entry |
|---|---:|---:|---:|---:|
|3,000|2,484 → 2,732.5 (+10.0%)|+17.5%|−33.2%|−15.1%|
|5,000|3,353.5 → 3,782.5 (+12.8%)|+19.6%|−22.4%|−8.9%|
|10,000|4,968.5 → 5,571 (+12.1%)|+18.7%|−15.2%|−4.3%|

[Baseline counts](baseline.csv) · [Final counts](final.csv) · [Protocol and earlier failures](execution.md). Values are means across seeds 197 and 311, with ratios computed from unrounded totals. The last column is a screening measure that includes legitimate holds. Clearing a queue changes subsequent traffic, so the aggregate comparison cannot attribute a percentage to each code change.

| Seed | Ambient | Median active | Entries | Stopped vehicle-s | Trips | Narrows / express exits | Peak hold s | Step p95 ms | Hash |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
|197|3000|3153|37837|232044|2774|362 / 35|341.2|3.41|003364522afc8784|
|311|3000|3145|37119|255025|2691|389 / 31|276.6|3.72|918385ab58689d6e|
|197|5000|5154|51035|561952|3868|557 / 52|520.9|6.38|4fb5ac6346747b21|
|311|5000|5145|49359|612970|3697|569 / 60|457.1|6.56|2ae693aec35f7b65|
|197|10000|10154|74086|1490407|5610|960 / 88|495.4|14.41|e783f05175547728|
|311|10000|10143|72504|1564044|5532|994 / 92|526.5|14.01|4719f11796ef3a7f|

Zero invalid samples and zero final time debt in all six. Headless throughput includes all connectors. Step timing excludes collection but includes competition with builds, Windows players and other tests, so compare Windows results separately. Express use fell at all three densities. Narrows stayed close at light and normal and increased at heavy. Faster circulation does not imply more freeway use on every corridor.

## Normal density by approach

Rates are vehicles/min summed over lanes and averaged across both seeds. Stopped seconds are mean cumulative vehicle-seconds over ten minutes, rounded. Short link endpoints and parking can cause different entry and exit counts even without a queue.

| Approach | Arrivals before → after | Crossings before → after | Stopped s before → after |
|---|---:|---:|---:|
|Milk both directions at 113|12.05 → 14.15|11.0 → 14.9|4,246 → 182|
|Crown 44 → 45|10.75 → 17.95|7.35 → 18.9|14,002 → 680|
|Crown 379 → 73|12.9 → 15.2|8.35 → 10.5|18,303 → 14,601|
|Crown 75 → 74|5.05 → 6.2|4.7 → 5.1|6,068 → 8,288|
|Exit 4 off 257 → 3|4.9 → 7.5|2.05 → 4.2|15,763 → 11,775|
|Airport 6 → 205|11.5 → 16.5|3.35 → 4.8|19,081 → 20,554|
|Produce 108 → 80|2.95 → 2.1|1.45 → 0.65|7,666 → 9,714|

Crown 75 → 74 used all three lanes more evenly (35/5/54 entries → 34/30/38 over both seeds), yet accumulated more delay. Exit 4 more than doubled crossings and permitted stopped time after a four-second gap dropped from 215 to 74 vehicle-seconds. Airport carried substantially more demand, with more total delay. Produce lost service even with fewer arrivals. Long priority gaps, spillback at Exit 6, and rigs trying to move over on Airport remain important QA cases. A truck on Airport 755 waiting for a legal gap to turn onto High accounted for the 520.9 s normal peak. The diagnostic calls that hold “Waiting for route” because the next connector is unbound. A more precise label would distinguish it from a missing route.

## Reproduction

Build Tools/TrafficBench in Release. Use the following example once per desired seed and target, without repeating the matrix during ordinary development.

    dotnet run --no-build -c Release --project Tools/TrafficBench -- --breakwater --active-matrix 5000 --traffic-seed 197 --seconds 600 --drain-seconds 10800 --flow-export Logs/compare --trace-lanes 1317,908,407,872

Use 120 s release for seed 311. The seed 197 release runs for up to 10,800 s and exits when empty. Compare both to the first 120 seconds on the baseline. Local logs are Logs/compareSEED-TARGET.log. Export fields are defined in the execution record. For the baseline the equivalent observer was run against untouched simulation sources in Logs/Observe. Summing the raw exports reproduced baseline.csv exactly.

For the focused cases replace the active matrix options after --breakwater with --flow-checks or --east-review. The latter drives East with periodic demand and parallel cross-street arrivals. The offsets change only the start of each signal cycle. Legacy --sprint-2 --intersection-review and Breakwater --priority-checks cover competing movements, reopening, asymmetric merges, freight and short-block release.

## When demand stops

The extended seed 197 tests let the original traffic leave under its own power. After 120 seconds 2,927 / 4,845 / 9,711 were still active, versus 2,989 / 4,952 / 9,748 on the baseline. Individual stops over 120 seconds at that point numbered 20 / 71 / 166 versus 0 / 34 / 187. Seed 311 finished the short release with 6 / 16 / 241 such stops versus 8 / 41 / 124. The heavy second seed was worse on that tail measure. Only seed 197 was run to full clearance.

All three extended runs emptied. Light and normal had 1 and 4 still active at +3,000 s and none by +3,600 s. Heavy went from 10,337 at cutoff to 7,421 at +600 s, 3,393 at +1,800 s, 531 at +3,600 s, 42 at +4,800 s and zero before +5,400 s. The harness prints the configured maximum of 10,800 seconds at the end, even on early completion. No ID was deleted to clear a blockage. Finite tests cannot rule out all possible cycles in other demand patterns.

## Safety and repeatability

- Release TrafficBench built without warnings. The formed queue reached 0.25 m/s at ticks 1, 12, 25, 40 and 56 relative to the first green sample. Twenty vehicles entered in 37.4 s under continuous permission. A separate blocked-receiver test let the neighboring lane clear first. The legacy single lane still averaged 1.83 s headway. Earlier rejected builds and the reason for their replacement are recorded in execution.md.
- The 120 s ordinary-car endurance and separate articulated sweep at 10,000 saw zero illegal turns or sampled overlaps in their respective checks. Freight recorded 912 turns, 52 arrivals, peak articulation 72.1 degrees and maximum center displacement 1.24 m/tick. Sweeps are finite and differ from the rendered physics simulation.
- 45,536 parking handoffs, 2,000 route parity cases and four physical missed exits passed. The 2,700 s household check at 350 ambient recorded 1,940 departures, 975 parking arrivals and 296 returns home. No household identity failure. The fixture uses a shorter departure window than the matched matrix.
- At 3,000, two 90 s matrix runs matched. The 60 s zero-intensity and disabled Director traces matched. The 90 s enabled replay matched with six starts under an 1,800 s deadline. This exercises the Director without claiming #81 balance.
- Green Means Go uses one approved implementation branch. A second comparison after the release fixes supersedes the rejected candidate results. No per-ticket density matrices.

## Previous Windows handoff · Breakwater-Go

Unity 6000.6.12f1, simulation 47aa875, seed 197, Director disabled, 2564 × 990, 60 simulated seconds after the 600-tick warmup. One sequential rendered run per density, alongside other validation. No ticks below target, unsupported samples, elevation errors, visible removals or proxy errors. These short runs establish real-time pace on this machine, not a guarantee for a whole session or other hardware.

| Ambient | Mean simulation step ms | Frame p95 ms | Run time s |
|---|---:|---:|---:|
|3,000|5.33|10.79|59.69|
|5,000|8.90|14.73|59.69|
|10,000|15.79|23.95|59.71|

The street audit passed 191,373 surface and connector samples and 1,906 express checks. All 203 signal heads matched across 31 signal groups and 453,120 movement states. Rail passed all nine gates. Coast recovery passed four of four. Workplace passed with an available bay. Full-lot behavior still needs human QA.

Both scripted manual-physics drives started fresh at 3,000 with the same traffic seed and the Director disabled. Freeway reached work over 11.44 km in 836.7 simulated seconds. Backroads took 1,133.7 s over 8.32 km, including a long wait on School. Each recorded one incident and one recovery. The requested acceleration was 20×, achieved 3.03× and 3.24× under concurrent load. This shows a viable longer but faster option for these inputs. The owner should judge lane readability, fairness and enjoyment.

Exact runtime checks passed 154/154 EditMode and 39/39 PlayMode. Logs are local in Logs/go-edit.xml, Logs/go-play.xml, Logs/Breakwater-20261217-134910-271, Logs/go-freeway.log and Logs/go-backroads.log. SHA-256 of Commute.Simulation.dll is C9E86F4020AB87BB42FF4C0F94BCBCF22148F98EB5944868FE6F22D6612C7D78.
