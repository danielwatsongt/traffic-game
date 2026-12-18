# Breakwater · PR #137 retest

17 December 2026 · runtime `73646b7` · [original run](../README.md) · [ranked junctions](ranking.csv) · [15-minute snapshots](snapshots.csv) · [heatmap](heatmap.png)

**Prior map.** For the current build see [Meadowbrook](../meadowbrook/README.md). To reproduce this earlier test use `Builds/Breakwater-Clearance/BeThereInFive.exe` on Breakwater, normal traffic, seed 197, mixed fleet, regular commuter schedules and Director off. Follow the Cloverleaf merge with a truck in the queue, then approach High along Airport. Watch for room to move over before the turn and for continued movement in the yielding lane. At Airport long 1 and Terminal short 1, check that drivers passing a driveway continue around the block and return smoothly.

## Two hours under demand

| Measure | Original | Corrected |
|---|---:|---:|
| Completed trips | 26,589 | 27,028 |
| Connector entries | 481,009 | 486,699 |
| Stopped vehicle-seconds | 12,436,100.6 | 11,865,474.5 |
| Junction quarters with a queue and no entries | 4 | 0 |
| Airport lane 755 entries | 22 | 222 |
| Peak low-speed hold on 755 | 6,212.45 s | 44.00 s |
| Invalid driver samples | 3 | 0 |

One measured TrafficBench session with 5,000 ambient vehicles on all 144,000 ticks after 600 warmup ticks. Scheduled vehicles were additional, with 5,815 total active at peak. The independent replay matched all 12 ten-minute summaries and the final motion hash `cedec32c40f70905`. Both runs reported zero invalid samples. The measured run reached 16.68× real time with p95 3.95 ms per step. Replay and release are excluded from the totals.

### Connector entries in each 15-minute window

| Window ending at minute | 15 | 30 | 45 | 60 | 75 | 90 | 105 | 120 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Feeder 972 | 47 | 24 | 30 | 16 | 16 | 23 | 38 | 28 |
| Feeder 1330 | 18 | 24 | 29 | 16 | 17 | 23 | 38 | 27 |
| Feeder 1331 | 55 | 23 | 30 | 16 | 17 | 22 | 39 | 27 |
| Junction 313 | 108 | 38 | 19 | 4 | 14 | 17 | 19 | 17 |
| Junction 321 | 68 | 50 | 39 | 176 | 81 | 73 | 167 | 131 |
| Junction 328 | 66 | 50 | 40 | 176 | 82 | 71 | 174 | 162 |
| Airport 755 | 23 | 25 | 23 | 27 | 25 | 28 | 40 | 31 |

Every feeder received service. Lane 972 gave up some of its previous share, from 291 to 222 entries, while 1331 rose from 130 to 229. At 75–90 minutes the three served 23, 23 and 22, compared with 41, 41 and zero. At second 90 the original Airport truck 5484 was already in 754 for High.

**Heavy congestion remains.** Airport / Terminal led the ranking with 215.35 stopped vehicle-hours, yet admitted at least 150 each quarter. At Cloverleaf 313 the worst quarter had just four entries. Driver 16506 followed 14532 on 1303, creeping from 7.5 m to 56.5 m between seconds 3,030 and 4,080. The lead queue was waiting for space in 904. That lane admitted only five in the quarter ending at minute 60. Driver 16506 crossed and reached 219.8 m on 904 by the end. The 1,232.9 s peak below 0.25 m/s warrants a visual check. No quarter boundary had a driver continuously below threshold for over 15 minutes. The only zero-entry windows with stopped time were at outbound boundaries 383, 388, 393 and 398, which have no onward movement and no remaining queue.

The last three snapshots had 1,658, 1,643 and 1,638 stopped vehicles. All 5,419 active vehicles cleared after supply stopped. One remained at +6,000 s and none by +6,600 s, within the 10,800 s cap. No evidence of accumulating citywide gridlock or stranded trips in this run. This single seed cannot establish that every queue will clear under all demand.

![Ranked stopped time across Breakwater](heatmap.png)

## Regression evidence

- **Multi-feeder merge** rotates from the last admission among ready heads. The selected head must wait for physical clearance. Nine rounds served each of the three feeders once per round, including the loaded semi, with spacing checked each tick. When one feeder was obstructed both others cleared and the truck entered after reopening.
- **Mandatory changes** prepare before a paired bend. A stopped requester can ask one follower with braking room to ease off briefly. All existing acceptance checks still apply. The upstream rig positioned before the bend. The dense queue case merged in 38.2 s with clearance and the yielding stream cleared.
- **Parking** clears a stale driveway target and uses legal return routing. The existing lane search handles a loop that reaches the same node from the other side when ordinary routing fails. A normal approach, all three original overshoots and a wrong-face Terminal approach each reached the original reserved bay with the same driver, visit and destination. The test checks position continuity and legal motion throughout.
- **Motion and integration** passed 154 EditMode and 39 PlayMode tests, seven TrafficBench groups including 45,536 parking path checks and four missed exits, and the compressed 2,700 s household check within those groups. The separate 10k motion run recorded zero jumps, heading deviations, illegal entries or overlaps in 120 s. The 10k freight run covered 975 turns with zero illegal turns or sampled contacts. The 3k and 5k freight screens were also clean.

The [original definitions](../README.md) still apply. All 3,232 rows reconcile to the 10,848 lane records and eight stopped counts. Local raw evidence is under `Logs/handoff` and `Logs/handoff-*`. To reproduce from the project root, use a fresh output directory.

```powershell
dotnet run -c Release --project Tools/TrafficBench -- --breakwater --flow-checks
dotnet run -c Release --project Tools/TrafficBench -- --breakwater --active-matrix 5000 --traffic-seed 197 --seconds 7200 --flow-export Logs/retest --drain-seconds 10800
```
