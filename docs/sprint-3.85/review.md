# Green Means Go · field notes and validation

## Drive it

Use **Builds/Breakwater-Go/BeThereInFive.exe** from this worktree. The default is a 2564 × 990 window. Start with Breakwater, traffic seed 197, normal (5,000) and Director off. Repeat on seed 311. For the first comparison, leave the commuter schedule and fleet unchanged.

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
