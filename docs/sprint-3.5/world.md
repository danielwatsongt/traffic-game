# Workplace and crossing validation · #50, #62, #63

## Focused checks

- TrafficBench `--sprint-2 --world-checks` passed on world seeds 0, 197 and 311. This covers the final legal lane for all three route preferences, forward and reverse dwell, speed and angle rejection, displaced and straddling footprints, bounded turnover, two queued competitors, player priority through actual occupancy and restart. The crossing fixtures cover seeded replay, solo activation, exposure and drain, an NPC yielding through a turn, herd queue discharge, farm overlap and boundary rules. Seed 197 also passed the later checks for an off-road player, inadequate braking distance and an invalid debug request.
- Seed 197 produced one cattle crossing through the paired WestFarm gates, seven deer sites and 26 signalized crosswalks. East Valley is arable. The initial 120 m cattle radius covers the WestFarm paddock extent of roughly 92 m along and 68 m across the road. Radius tuning and approach visibility still need human review.
- The updated PlayMode scene restart test passed in the six-test focused rerun. It verifies that stopping at the entrance keeps the clock running, checks actual pavement under the bay and holds a reversed car through the required dwell.

## Windows player

| Probe | Observed result |
|---|---|
| `-commute-lot-check -commute-occupied 0` | 131 surface and clearance samples, bay 1, completed at 3.40 s |
| `-commute-lot-check -commute-occupied 10 -commute-double-park` | 131 samples, one departure, bay 8, completed at 17.15 s |
| `-commute-lot-drive -commute-time 50 -commute-density 0 -commute-occupied 9 -commute-director -commute-intensity 100` | Seed 197, race activated, entrance at 21.45 s, 21.05 s of exposure, bay 2, parked at 44.8 s, no incidents |

The first two probes place a car at the entrance and then in a free bay. The third starts on lane 260 and drives through Work, the driveway and the aisle using steering, throttle and braking. Employee traffic comes from the covered garage. The variant with zero road traffic isolates competition in the lot. Exposure measures overlap with the active intervention and cannot establish incremental delay by itself.

An earlier full Freeway drive kept targeting bay 9 after an employee occupied it. The validation driver now checks the aisle before choosing a bay, reconsiders lost spaces and avoids road recovery maneuvers inside the lot. The focused drive above passed after the change. Record full-route reruns separately. In an independent seed 197 simulation with 1,000 vehicles, lane 48 held 31 vehicles at 500 s with natural crossings enabled and 32 with them disabled. The neighboring lanes held 0/1 and 3/2 respectively. Congestion on that approach persisted in both runs.

## Owner checks

Use F3 to inspect bay occupants, intent, waiting drivers, occupancy on restart, parking mode and crossing site eligibility. Use F9 Solo and Trigger Now near an eligible site. Try beating a rival to a free bay, parking backward and waiting through a full lot. At WestFarm and at a turning crosswalk, verify approach visibility, braking, escape space and queue release. Clear or disable the Director during a crossing and watch the committed actors finish. Repeat with the Director off to check ordinary activity.
