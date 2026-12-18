# Ranch Circle · test drive and decision

[Earlier signal diagnosis](opening.md) · [Earlier two-hour run](README.md) · [Matched results](circle.csv)

**Keep the 60 m radius, single-lane circle with a separate right turn for westbound Ranch traffic.** More drivers reached the freeway during the opening commute on both seeds, and fewer stopped inside Meadowbrook. The initial circle alone left one Ranch approach unserved. That version was discarded.

## Drive it

Use `Builds/Breakwater-West/BeThereInFive.exe`. Choose Breakwater, normal traffic (5,000), seed 197, standard household schedule, mixed fleet and Director off. Repeat with seed 311. Try Lark north from Meadowbrook, then come from the east on Ranch and take the right-hand slip. From Juniper, drive the Perimeter toward Exit 8 and look for joining traffic on the right.

![Roads around Ranch Circle with access to Perimeter West](circle.png)

Lark enters the circle and takes the **second exit** to Perimeter West. Existing circulating traffic has priority. Once a waiting Ranch driver has spent 15 s at the next entry, an approaching Lark driver can leave an opening. That additional yield condition expires after 20 s of the Lark driver's own wait. Ordinary clearance checks still apply. No traffic stops inside the circle to grant priority. The Ranch slip and circle exit take turns at the ramp merge. The freeway still goes from two lanes to three and back to two before Exit 8.

## Opening commute

The start and end times below are relative to the end of the 129-tick warmup. TrafficBench used world 197 and the original trip settings, including corridor demand 0.78. The CSV includes overlapping time windows, so its rows should be compared individually. Counts are observed starts of the ramp-to-freeway connector. Empty time is the number of one-second samples with no vehicles occupying the added lane. The signal and circle use different road graphs, so identical seeds do not reproduce identical individual trips.

| Measure | Signal · 197 | Circle · 197 | Signal · 311 | Circle · 311 |
|---|---:|---:|---:|---:|
| Joins from 2 to 4 min | 13 | 22 | 14 | 18 |
| Empty seconds in that window | 80 | 41 | 64 | 57 |
| Longest gap in that window | 27.1 s | 27.0 s | 22.6 s | 24.7 s |
| Joins in first 10 min | 69 | 135 | 93 | 161 |
| Vehicles leaving Lark in first 10 min | 62 | 126 | 63 | 141 |
| Mean stopped on Lark in first 10 min | 15.8 | 4.2 | 14.3 | 2.5 |
| Mean stopped on the three feeding approaches at Paddock/Lark | 38.9 | 18.9 | 37.4 | 15.1 |

**A quiet pass is still possible.** On seed 197 the ramp sent vehicles at 157 s and 184 s with a gap in between, including the estimated player arrival at 176 s. The extra demand on the freeway was most apparent at other points in the window. No changes to spawn timing, vehicle supply or trip selection.

## Sustained flow and limitations

- Over 45 minutes on seed 197, joins increased from 290 to 486. The first scheduled household reached the merge at 8:30 instead of 19:39. By 45 minutes 51 first household trips had joined, up from 20. Seed 311 recorded 486 joins and 38 first household trips, with the first at 7:52. The seed 311 signal control lasted 10 minutes only.
- Both ramp feeders discharged in every five-minute interval in the two 45-minute circle runs. The largest sampled low-speed age at the head of either feeder was 23.65 s. The longer waits were for westbound Ranch drivers continuing to the circle past the slip, with peaks of 72.2 s and 94.8 s. That is a real cost for through traffic.
- The third lane stayed occupied throughout the last ten minutes on seed 197. The congested freeway admitted 46 vehicles from the ramp in those ten minutes versus 56 with the signal. The improvement is strongest in the opening commute. The two-hour citywide figures in the earlier report apply to the signal map.

## Rejected trials and checks

The first single-lane circle admitted no westbound Ranch drivers in ten minutes on seed 197. Increasing radius and adding a second circulating lane each left waits of several minutes. A right-turn slip relieved most Ranch traffic but through drivers still needed gaps. One trial then left a truck waiting at the ramp merge for over six minutes. The final trial reused the existing admission order for congested merges. An isolated test replicated a tractor losing its turn to a second car and now verifies that it enters after one.

TrafficBench verified 425 nodes reachable from home and back, 858 directed home/job routes, 27,977 freeway clearance samples, 56,404 parking path checks, all 14 roundabout entries and the three Perimeter exit signs. The separate 10,000-vehicle, 120-second motion and freight runs found no illegal moves, jumps, heading deviations, overlaps or sampled contacts. TrafficBench reported manifest `92cbc5fb1b66f08a`. Unity reported `5a8340afc6125d08`. The checks compare within each runtime and both reached all 425 nodes. Raw traces are local in `Logs/PairTrace`, `Logs/Signal311`, `Logs/CZ197` and `Logs/CZ311`. Only the map geometry and neighborhood controls changed for the comparison.


Windows runtime `a8d906c` passed all 154 EditMode and 39 PlayMode tests and both player smoke phases. Street checks sampled 194,707 positions. No failures in street, tunnel or parking checks and no signal mismatches. The Lark capture shows the Perimeter W second-exit sign. Human driving QA is pending.
