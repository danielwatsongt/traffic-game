# Meadowbrook · westbound Perimeter

17 December 2026 · PR #137 · runtime `523a35d` · [Junction ranking](ranking.csv) · [15-minute snapshots](snapshots.csv) · [Heatmap](heatmap.png) · [Earlier topology](../retest/README.md)

## Drive the new section

See [Ranch Circle](circle.md) for the current player, map and matched comparison. The endurance run and map below used Meadowbrook-2 with a signal at Ranch. See the [opening commute diagnosis](opening.md) for why a driver can miss most of the ramp arrivals. Choose normal Breakwater traffic with seed 197, mixed fleet, usual schedules and Director off. Take the westbound Perimeter from Juniper toward Exit 8, or take Lark north across Ranch to try the ramp. Compare staying left for Spine with making room for a driver joining on the right, then taking Exit 8.

![Meadowbrook streets and route to the freeway](route.png)

The flyover clears both carriageways. The two westbound lanes continue side by side, and ramp traffic has its own third lane on the right. The 275 m section includes both tapers and about 176 m of full-width lane. Drivers can move left early or use the existing zipper at the end. There is a lane-end sign. The eastbound carriageway still has two lanes. The original High and Spine exits remain available.

The two connections to Ranch give residents a way home. Lark has a signal at the ramp entrance. Paddock has an all-way stop at its eastern end. Those controls add delay to travel on Ranch. Inside the neighborhood, unsigned crossings use the same rolling approach as Juniper. The new district uses the existing residential destinations, apartment courts and home parking. It adds no artificial traffic source or forced freeway route.

### What the driver encounters

At minute 36 the head of Exit 8's queue was waiting at a red signal. Traffic on lane 1360 was waiting for a gap onto that exit. The queue extended back into the lane drop. Two minutes later the count below 0.25 m/s in the 1360 trace had fallen from 25 to 2. At minute 45, the median speed in the left through lane was 66 km/h, compared with about 3 and 4 km/h in the next two lanes. These are single observations including connector occupants. A driver continuing toward Spine has a reason to get left before the merge.

## Two-hour run

Seed 197, Director off, normal parking schedules and mixed fleet. TrafficBench kept 5,000 ambient vehicles on all 144,000 measured ticks after 600 warmup ticks. Scheduled drivers were additional. The city completed **26,331 journeys** and recorded **498,815 connector entries** with **11,668,769.30 stopped vehicle-seconds**. No invalid motion samples. Each of the 3,360 junction records reconciles with the underlying 11,232 lane records, including the stopped population at each boundary.

The stopped population at the last three snapshots was 1,531, 1,433 and 1,702. After cutoff all 5,543 active vehicles cleared. Two remained at +7,200 s and none by +7,800 s. The release was separate from the measured run. There was no accumulating citywide gridlock in this session.

The counts below are departures into a connector during each 15-minute interval. The third-lane count at the taper excludes drivers who merged early. Drivers can also change into that lane. The ramp and taper counts measure different events.

| Window ending at minute | 15 | 30 | 45 | 60 | 75 | 90 | 105 | 120 | Total |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| On-ramp to third lane | 103 | 103 | 83 | 54 | 65 | 71 | 53 | 72 | 604 |
| Left through lane | 116 | 159 | 277 | 288 | 315 | 325 | 304 | 356 | 2,140 |
| Middle lane at taper | 161 | 186 | 58 | 56 | 67 | 80 | 70 | 50 | 728 |
| Third lane at taper | 20 | 34 | 49 | 56 | 60 | 78 | 71 | 46 | 414 |
| Exit 8 westbound off-ramp | 68 | 66 | 55 | 74 | 75 | 83 | 78 | 65 | 564 |
| Lark to Ranch | 75 | 82 | 69 | 84 | 81 | 88 | 110 | 99 | 688 |
| Paddock to Ranch | 57 | 66 | 78 | 102 | 99 | 112 | 107 | 81 | 702 |
| Store exit at Juniper Parkway | 23 | 12 | 17 | 14 | 0 | 13 | 12 | 14 | 105 |

At the merge, all three lanes together served 297–483 vehicles per quarter. Peak continuous time below 0.25 m/s reached 55.40 s on the ramp and 56.15 s on the added lane. The same measure reached 69.70 s in the middle lane.

### Congestion and tradeoffs

- The new lane received 604 vehicles from the flyover. In minutes 45–60 the middle and added lanes each sent 56 vehicles across the taper. The left lane passed 288. Both outer lanes kept making progress while Exit 8 backed up.
- Paddock / Lark (416) ranked ninth for stopped time. Its short block north to the Ranch signal filled during peak demand. The crossing served 147–183 per quarter with a maximum low-speed stretch of 36.05 s. At Exit 8 (7), entries rose from 3,075 to 3,352 and total stopped time rose from 130.8 to 138.1 vehicle-hours.
- Compared with the earlier 73646b7 run, completed trips fell from 27,028 to 26,331 (−2.6%). Connector entries increased by 2.5% and stopped vehicle-seconds decreased by 1.7%. The extra junctions themselves affect connector counts. These results support keeping the new driving choice. They do not demonstrate an overall throughput improvement.
- No junction had zero departures over a quarter and a queue left at its end. The zero-entry windows with stopped time were outbound boundaries 383, 393 and 398, which have no onward movement, and the Water Tower home endpoint 118, with one 0.05 s parking approach tick. Junction-wide totals can hide an unserved lane, as at Store exit.

![Stopped time on the expanded map](heatmap.png)

### Long waits elsewhere

At Juniper Parkway / Produce (80), semi 8733 on Store exit was waiting for a gap to cross the priority road toward Produce. The lane admitted nobody during minutes 60–75, while the junction as a whole served 377. At minute 75, 33 cars were queued behind the semi. Its approach recorded a 1,066.60 s peak. By second 4,710 the semi was moving through the network again, observed on lane 252. The approach served 13 in the following quarter. This was temporary starvation, and the priority rule still warrants attention. The previous run also had long waits here, though the junction peak was lower at 538.65 s.

At Cloverleaf 313, car 10371 moved slowly behind 9566 on lane 1303. It reached the connector and then lane 904. Its low-speed clock included forward movement. This is different from the stationary head on Store exit.

## Checks and limits

- Unity passed 154 EditMode and 39 PlayMode tests. TrafficBench passed the flow, priority, routing and parking, freeway, curb, guidance and scheduled household checks. In the compressed 2,700 s schedule there were 2,057 exits, 1,081 parking arrivals and 294 returns home.
- The 420 nodes were reachable from home and back. TrafficBench verified 858 directed home/job pairs and 27,945 freeway clearance samples. The ramp is the sole feeder for the added lane. The original two through lanes retain their positions at the join. The two outer lanes feed the same receiver at the taper.
- An Airport tractor can now recover a missed lane choice by going via Ranch and Meadowbrook. The regression follows that route onto the Perimeter. With that option disabled only in the test, the original dense-queue maneuver still completes in 38.2 s with physical clearance.
- The first Meadowbrook build had an 8 cm surface conflict at an apartment entrance. The replacement passed all 5,432 parking bays, 768 ramp checks, 1,168 approaches, 194,548 road samples and 461,760 signal movement checks. The separate 120 s, 10,000-vehicle screens recorded no illegal entries, jumps, heading deviations, overlaps or sampled freight contacts.
- Compare the earlier run with care. The graph, signal count, route choices and scheduled household population all changed. The same seed cannot isolate the effect of the extra lane. Human assessment of the lane drop, sign readability and drive remains open.

The [original definitions](../README.md) still apply. The main run used graph `6872679b0368386c`, measured motion hash `78147b9900b38681`, 17.31× step rate and p95 3.34 ms per simulation step, with zero final debt. No separate long replay of this map. Local evidence under `Logs/mb2` and `Logs/mb2-*`.

```powershell
dotnet run -c Release --project Tools/TrafficBench -- --breakwater --active-matrix 5000 --traffic-seed 197 --seconds 7200 --flow-export Logs/MeadowbrookRepeat --drain-seconds 10800 --trace-lanes 1361,1357,1358,1360
```
