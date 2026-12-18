# Breakwater · original two-hour traffic endurance

> **Pre-fix evidence** · See the [PR #137 retest](retest/README.md) for the original corrections and [Meadowbrook](meadowbrook/README.md) for the current map and build. The failures and merge hold below describe the original run.

17 December 2026 • Sprint 3.85 • #126 • [PR #137](https://github.com/danielwatsongt/traffic-game/pull/137)

**Traffic kept moving citywide, but two local failures need attention.** Three Cloverleaf junctions went at least a full quarter hour without admitting any vehicles while queues remained. At Airport, one semi waited over 103 minutes while its junction continued serving other traffic. Both problems eased before demand stopped. The full release emptied the network. **Hold merge for a failed motion check.** Three cars jumped backward to the Airport long-stay entrance. These measurements describe the tested build with that defect present.

[Ranked nodes](ranking.csv) • [15-minute snapshots](snapshots.csv) • [Lane counts](lanes.csv) • [City totals](citywide.csv) • [Selected driver observations](traces.csv)

![Breakwater congestion map with the ten largest cumulative delays](heatmap.png)

## Citywide flow

The session completed **26,589 trips and 481,009 connector entries**. Scheduled commuters pushed the maximum active count to 5,823. Mean stopped population rose with the commute, then stayed between 1,737 and 1,893 after the first interval. The first hour produced 14,984 trips and the second 11,605. The startup burst accounts for part of the difference. Comparing minutes 30–60 with 90–120, trips fell from 6,480 to 5,788 while mean stopped population went from 1,851 to 1,799. Traffic slowed locally and long waits accumulated, but the network never stopped discharging or showed a continually growing citywide queue.

| End minute | Active | Connector entries in interval | Trips in interval | Mean stopped | Stopped at end | Held over 120 s at end | Oldest wait at end |
|---|---:|---:|---:|---:|---:|---:|---:|
|15|5,420|72,742|5,117|1,097|1,534|28|821 s|
|30|5,814|63,746|3,387|1,737|1,885|35|1,721 s|
|45|5,557|59,016|3,211|1,892|1,804|144|2,621 s|
|60|5,474|59,945|3,269|1,810|1,862|274|3,521 s|
|75|5,425|57,019|2,958|1,806|1,990|342|4,421 s|
|90|5,456|56,083|2,859|1,877|1,815|470|5,321 s|
|105|5,488|54,684|2,803|1,844|1,810|455|1,894 s|
|120|5,442|57,774|2,985|1,755|1,743|288|896 s|

At minute 90, 335 vehicles had individual holds longer than 15 minutes. At minute 120 none did. That recovery occurred while full demand was still running.

**Separate release check.** With new demand off, 5,039 remained after 120 s, 2,236 after 20 minutes, 389 after an hour, 15 after 80 minutes and one after two hours. The final vehicle cleared before the next ten-minute sample. The log prints the configured 10,800 s cap even on early completion. There was no permanent standstill in this seed. Release alone does not establish fair service under load.

## Where the time went

The top ten nodes accumulated 42.8% of 3,454.5 stopped vehicle-hours. Rank uses cumulative stopped time across the incoming lanes and their connectors. **Peak queue** is the largest approach queue visible in the eight snapshots. The **longest hold** comes from the full 20 Hz record.

| Rank | Node | Location | Stopped vehicle-hours | Arrivals | Departures | Peak queue | Longest hold |
|---:|---:|---|---:|---:|---:|---:|---:|
|1|205|Airport / Terminal|230.1|1,886|1,283|159|332 s|
|2|75|Crown / Offices / Saddle / Radio|174.7|2,206|1,612|194|184 s|
|3|0|Juniper / Outer / Exit 1|168.5|2,162|2,012|105|162 s|
|4|314|Cloverleaf distributor|142.6|414|347|65|1,460 s|
|5|73|Crown / High|139.2|2,980|2,966|152|190 s|
|6|81|Juniper / High|136.5|4,252|4,208|116|92 s|
|7|310|Perimeter / Cloverleaf merge|135.8|2,188|2,067|97|1,442 s|
|8|7|High / Exit 8|121.1|3,243|3,133|103|120 s|
|9|8|Crown / Exit 9|117.3|2,263|2,253|117|100 s|
|10|80|Juniper / Produce / Store exit|111.2|3,127|3,100|69|460 s|

**Recurring pressure.** Airport / Terminal admitted 121–200 vehicles every quarter hour. Its stopped count peaked at 159 and ended at 101. Crown 75 peaked at 194 and ended at 39. Each served traffic in every interval. These are high-volume queueing problems. Optimizing only the top three would miss both the worst individual hold (rank 22) and the longest full interruption (rank 27).

## Why three junctions lost discharge

A departure is a vehicle entering its connector. The following are **all four windows with zero entries and a queue still present at the snapshot**. Vehicles already crossing remain attributed to the source lane until they reach the receiving road.

| Minutes | Node | Arrivals | Departures | Stopped on approach + in connector | Oldest vehicle at end | Age | Departures next interval |
|---|---:|---:|---:|---:|---:|---:|---:|
|75–90|313|0|0|14 + 17|9084|1,166.7 s|0|
|90–105|313|2|0|16 + 16|11320|594.0 s|12|
|75–90|321|0|0|17 + 19|12838|1,109.6 s|8|
|75–90|328|14|0|48 + 27|18080|1,039.4 s|7|

**The common obstruction was downstream at node 310.** In minutes 75–90, three incoming lanes shared Perimeter lane 975. Lanes 972 and 1330 admitted 41 vehicles each. Lane 1331 admitted zero. Lane 975 itself served 80 vehicles. Node 310 served 291 across all movements, concealing the starved feeder.

- **313** fed 1303 → 904 → 1331. At minute 90 driver 9084 was held in the connector to 904. By minute 105 it had moved onto 904, but the queue still prevented new entries at 313. This distinction matters when interpreting two successive zero counts.
- **321** fed 1317 → 908 → 1327 → 1329 → 1331. The lead on 1317 reported receiving-lane traffic. Neither 908 nor 1327 nor 1329 admitted a vehicle in that interval.
- **328** fed 911 and 1315 into 1317, backing up behind the same queue. Fourteen vehicles arrived despite zero entries at this node. The queue propagated as far as Wash lane 1094. Nodes 321 and 328 recovered to 36 and 28 departures respectively in the last quarter.

**Why the feeder starved.** Semi 11512 stayed at stations 104.2–104.3 m near the end of 1331 in the samples from minutes 72 to 90, following through the taper. TrafficBench confirmed a three-feeder zipper with paths of 144.20, 142.35 and 142.73 m. [CompetingFeeder and FreewayLead](../../../Assets/Simulation/FreewayFlow.cs) check the last admitted feeder and available gap. Two smaller streams can alternate while neither leaves the space a 17 m rig needs. There is no protected next turn for the third stream. The two-feeder correction does not apply here.

A small isolated control using that baked merge queued 13 cars on each of 972 and 1330 at 7 m spacing and put the third claimant 0.25 m from the mouth of 1331. All had desired multiplier 0.045 and headway 1.3 for a creeping queue. With a passenger car as claimant it entered in 11.8 s after two others. With a loaded semi it entered in 175.1 s after all 26. The control isolates the mechanism, not the magnitude of real demand. In the endurance session 11512 was on 975 by second 5,820. Feeder 1331 served two vehicles in minutes 90–105 and 18 in the last quarter.

**Other zero counts.** Of 148 node-windows without a departure, 77 had no arrivals or stopped time, 67 had arrivals but no queue at the boundary, and the four above retained queues. The unqueued cases include outbound gateways, dead ends, trips ending on the link and lightly used roads. None accumulated more than 14.25 stopped vehicle-seconds in a zero-entry quarter. Dry Creek lane 552 is a useful lane-level counterexample. It logged 70 link arrivals and no connector entries during minutes 45–60, but the sampled vehicles were headed to destination 155. The node still served Ranch and the longest hold recorded on 552 through that point was under 29 s.

## A truck trapped in moving traffic

Node 86 admitted 222–279 vehicles in every interval. Nonetheless, semi **5484** on Airport lane 755 stayed at station 829.7 m from the 90 s sample through second 6,270. The continuous hold peaked at **6,212.45 s** as it changed lanes. It had moved to 754 by second 6,300. Another semi, 10757, was waiting at the same spot for 895.85 s at the two-hour mark.

The stored plan required High lane 282. Only 754 could reach it. Lane 755 could take Ranch 559 but the freight search found no onward path to destination 398 from there. [Approach preparation](../../../Assets/Simulation/Traffic.cs) therefore held the rig about 88.6 m before the junction. “Waiting for route” masks a compulsory lane change. The neighboring queue offered insufficient clearance at the sampled positions. At minute 75 another tractor was centered just 0.7 m behind the truck on the adjacent lane. With the adjacent lane empty, a focused reproduction from the same station reached 754 → 282 in 16.1 s. No rail exclusion applied. The truck was effectively trapped under load, though it did eventually move.

**Suggested priority.** First test a fair turn for the third merge feeder that lets existing traffic clear before admitting a long vehicle. Then test earlier lane commitment or cooperative gap creation for mandatory turns without a freight-legal alternative. Retain the current physical clearance checks. No gameplay changes were made for this validation.

## Failed motion check · Airport long 1

The original run returned code 1. A diagnostic replay logged the following invalid samples. All were negative speeds on lane 749, outside the junction, in the overtaking state with a parking limit of 72 m. The backward step is the magnitude of the reported speed times the 0.05 s tick duration.

| Elapsed after warmup | Simulation tick | Driver | Reported speed | Backward step |
|---|---:|---:|---:|---:|
|38m 21.00s|46,620|593|−15,095.96 m/s|754.80 m|
|41m 02.45s|49,849|653|−349.41 m/s|17.47 m|
|41m 53.75s|50,875|441|−16,029.58 m/s|801.48 m|

[StepVisits](../../../Assets/Simulation/ParkingVisits.cs) applies the reserved entry station when the driver's lane matches the door. It does not check whether the entrance is already behind the car. [Traffic.Step](../../../Assets/Simulation/Traffic.cs) takes the minimum of this limit and forward progress, then calculates speed from the resulting negative displacement. In an isolated first-step reproduction with an on-road visit to Airport long 1, starting at 826.7979 or 873.4788 m sent the car to 72 m and reproduced the two largest negative speeds. Starting at 32 m advanced normally. This is a separate defect from the wait at node 86.

A missed entrance needs forward-only recovery around the block, retaining the driver's identity, parking reservation and exact door. A speed clamp alone would leave the position jump. Recheck both the ordinary arrival and missed-door cases before relying on long-session safety.

## Measurement notes

The single measured TrafficBench run used simulation 47aa875, sprint branch work through 1b7c387, graph 1d4ed7a2e2b68d77, default world and traffic seed 197. Mixed fleet and standard parking schedule enabled, Director disabled, 600 warmup ticks then 144,000 measured steps at 20 Hz. All steps retained exactly 5,000 ambient vehicles. Scheduled drivers on the road are additional. Parked and pending vehicles are excluded. Step-only rate was 19.25×, p95 2.83 ms, with zero final time debt. This is a headless endurance test. The ten-minute hash 4fb5ac6346747b21 matched the earlier sprint comparison. The release and diagnostic replay are excluded from the measured totals.

- Each snapshot covers one non-overlapping 15-minute window. Arrivals are new trips and observed arrivals on an incoming directed link, excluding lane changes within that link and initial occupants. Departures are starts of connector traversal. A vehicle can end its trip, park or change lanes without starting a connector. A zero entry count by itself does not prove a blockage.
- Queue is the count below 0.25 m/s on incoming lanes at the boundary. Connector occupants below the threshold are separate. Total stopped, oldest vehicle and stopped vehicle-seconds include both. The oldest wait is the driver's current continuous low-progress time, which can carry over across intervals or lane changes. It can include creeping. Blank identity fields mean nobody was stopped. The trip counter distinguishes repeat visits by one driver.
- The 3,232 node rows cover all 404 nodes, including seams and gateways. The 10,848 lane rows reconcile to the arrivals, departures and stopped seconds in every node row. Zero-discharge review used all nodes, not just the top ten. Selected driver rows use negative connector station for a car still on the lane and −1 for an unbound next lane. Positions are rounded. Stop labels are immediate observations and can name the follower's constraint.
- The map uses the existing Sprint 3.75 survey geometry and the current baked road export. Mark size and color encode cumulative stopped time, not current queue length. A queue counts at the receiving junction, even when its head is blocked farther downstream.
- Local evidence is in Logs/TwoHour, Logs/TwoHourCheck and Logs/verifyTwoHour.log. Reproduce the primary run from the Unity project root with the existing bench.

    dotnet run -c Release --project Tools/TrafficBench -- --breakwater --active-matrix 5000 --traffic-seed 197 --seconds 7200 --flow-export Logs/TwoHour --drain-seconds 10800

The diagnostic replay used the same 7,200 s inputs without the export or release. All 12 ten-minute summaries and the final motion hash ae7e5c670ef56c62 matched. Both runs recorded exactly three invalid samples. The replay provides the driver-level error details only and is not counted as additional exposure.
