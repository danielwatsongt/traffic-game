# Rail service orders · #82 and #81

Traffic still owns the clock. Director dispatches use the same portal and block checks as natural and manual service. Each alignment allows one order at a time. Freight and light rail can operate together. A freight order can reserve a future slot for up to 75 s. At actual dispatch the service rechecks direction, spacing, crossing relevance and the player arrival band. A manual freight booking takes priority. The slot, length and budget commit at dispatch. Clearing the Director releases pending reservations, restores normal speed or dwell through ordinary acceleration and leaves a dispatched consist intact.

Technical Difficulties targets a stop with four metres of train before the crossing centerline at the tail end. It needs service braking room and permits at most 12 seconds of added standstill. A long-running gate also ends a speed or stop order. Occupied crossings and block protection take precedence over reopening deadlines. The warning controller and GPS use the same speed, deceleration, standstill and restart forecast. Extended Dwell waits at a station. It never grants a contested block.

## Focused runs

Use Release TrafficBench with `--sprint-2 --rail-service-checks` for the 7,200-second normal and stress schedules, 28 approaches, spillback, release, NPC commitments and GPS observations. Both seed 197 natural and seed 311 stress service replays passed. Use `--sprint-2 --rail-power-checks` for seven independent Solo trials. Each uses the seed 197 arterial geometry and current GPS observations, varying initial route station and timetable warmup to exercise the relevant window. Every case matched a fresh replay, had an observable change, reached a closed crossing and passed its disable check. One mixed trial changes the test observer's approach while the trains run continuously, overlapping a freight stall with a light-rail dwell.

| Power | Encounter seconds | Longest observed target closure, seconds |
|---|---:|---:|
| Perfect Timing | 2.85 | 45.90 |
| The Neverending Train | 2.85 | 61.15 |
| Double Trouble | 10.20 | 45.90 |
| Technical Difficulties | 2.85 | 74.50 |
| Slow Freight | 2.85 | 62.65 |
| Extended Dwell | 1.00 | 16.20 |
| Express Service | 2.85 | 43.35 |

The longest closure column includes natural trains on the same crossing. Double Trouble produced two separate closures. A stationary 20-car cohort placed on the second warning queued and cleared after reopening. The tests check warning time, block occupancy, opposing trolleys, acceleration, constant consist length and follower separation.

## Arrival tuning

Use `dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --rail-power-checks --survey`. Compare the prior RailPowers.cs from eabcaab with the revised scheduler against the same simulation snapshot. One full regional route per world and traffic seed. Both runs use 1,000 vehicles, enabled fleet, 600 warmup ticks, all powers at intensity 100, lane speed × 0.82 and 15 m/s connectors. Observations follow the legal route without reacting to hazards. Exposure measures overlap with a gate or queue. These samples cannot establish human delay, safety in Unity physics or win rate.

The previous scheduler clipped a long desired dispatch wait to 74 seconds. On both Backroads probes H3 opened at 271.25 seconds before the player arrived. The revised scheduler lets the next normal corridor assessment bid when a reservation can reach the desired time. Once reserved, it tolerates normal ETA jitter during commitment. A speed change, extra dwell or technical stop now needs to reach likely arrival within four seconds. An early station departure retains the fast bound because the natural dispatch window is brief. No extra sensor, shortened warning, or increase in probability was needed.

| Seed and preference | Grade crossings | Before, encounters / starts | After, encounters / starts | Revised exposure, seconds |
|---|---|---:|---:|---:|
| 197 Arterial | H2, L1 | 1 / 1 | 1 / 1 | 2.10 |
| 197 Freeway | None | 0 / 0 | 0 / 0 | 0 |
| 197 Backroads | H3, L2, L3 | 0 / 2 | 2 / 2 | 4.65 + 3.65 |
| 311 Arterial | H2, L1 | 1 / 1 | 1 / 1 | 6.70 |
| 311 Freeway | None | 0 / 0 | 0 / 0 | 0 |
| 311 Backroads | H3, L2, L3 | 0 / 2 | 2 / 2 | 5.35 + 4.25 |

Overall exposure increased from 2 of 6 to 6 of 6 starts. Both revised Backroads stalls also reported bypass because the probe passed on another lane. The probe does not simulate physical passage around the gates. Both seeds informed this tuning, so a further independent seed and owner drives remain valuable.
