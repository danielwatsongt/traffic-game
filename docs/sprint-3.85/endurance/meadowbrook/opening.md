# Meadowbrook at the start of a commute

17 December 2026 · [QA route](README.md) · [minute counts](opening.csv)

**The queue is upstream of the ramp.** Residents often plan to take the freeway. They reach it much later than a player leaving Juniper, and traffic from the initial fill arrives in groups. No timing, routing, traffic volume or junction changes were made for this investigation.

## What a westbound player sees

The screenshot places the player 1,185 m from the end of lane 979 at 123.85 s and 89 km/h. Another 108 m takes the through lane past the join. At a steady pace that places the driver alongside the new third lane at about **2:56**. Traffic, braking and starting route can change the time. I checked seconds 120–239 around that estimate. The third lane had no vehicles in **80 of 120** one-second observations. Cars can move left as soon as they have room.

| Elapsed minute | Entered ramp at Ranch | Started merging onto Perimeter |
|---|---:|---:|
| 0–1 | 5 | 17 |
| 1–2 | 8 | 5 |
| 2–3 | 4 | 8 |
| 3–4 | 4 | 5 |
| 4–5 | 8 | 3 |

In the first four minutes the 35 freeway arrivals all belonged to initial traffic. Eighteen were already on the ramp during warmup. Thirty had a Meadowbrook route origin and five came from elsewhere. In minutes two to four, arrivals grouped around 126–131, 155–162, 175–177, 188–193 and 220–227 seconds. A driver could see several vehicles together or miss the whole group.

Over the 45-minute diagnostic, 279 vehicles entered the ramp at Ranch (**6.2/min**) and 290 began the freeway join (**6.4/min**). Median time between those two connector entries was 69.8 s for observed complete traversals. The separate [two-hour run](README.md) had 604 joins (**5.0/min**). Different warmup and corridor settings make these distinct trials.

## What held them back

1. **The block between the two junctions filled.** In the first 240 s, Paddock/Lark admitted 55 northbound vehicles into Lark. Nine started on that link. At the Ranch signal only 26 exited, leaving 38. Of the 26, 16 entered the ramp, seven turned west on Ranch and three turned east. Another five entered the ramp from Ranch. The alternative Paddock outlet released 13 onto Ranch.
2. **The signal batches departures.** Lark got 75 seconds of ordinary green across five 48 s cycles, measured once per second. The lead driver reported red in 127 samples. Each of the three neighborhood approaches at Paddock/Lark reported blocked downstream storage in 67–71 samples. Drivers must leave space ahead. The flyover had no stationary queue in these samples.
3. **Parked households start behind existing queues.** Parking schedules begin at tick 600, about 24 s after this 129-tick warmup, and spread departures over 30 minutes. The median due time was 15:53. Fifteen of 116 were due by minute four. Thirteen had actually driven out and ten planned to use the ramp. None had reached Ranch. The first resident to reach the ramp, driver 737, joined a neighborhood street at 1:48, entered northbound Lark at 10:33, entered the ramp at 18:32 and began the freeway join at 19:39.

## Who chooses the freeway

- **Scheduled households.** 112 of 116 made their first road departure by minute 45. Of those, 66 (59%) initially chose the new ramp, serving downtown and Bowl destinations. The other 46 had Airport or Terminal destinations. Only 36 had crossed onto Ranch or into the ramp by the cutoff, 22 via Lark and 14 via Paddock. In total 21 entered the new ramp, 20 began the merge, and 22 reached a freeway by any route. The rest include unfinished trips, so these observed counts are lower bounds on eventual use.
- **Ambient traffic.** In the first four minutes 158 additional ordinary trips originated in Meadowbrook. Of those, 87 (55%) planned to use the ramp. By minute 45, 80 had joined via this ramp and 86 had reached a freeway by any route. The queued demand includes more than just scheduled residents.

## What to test next

First compare a modest increase in Lark through-green at Ranch against the same opening with unchanged demand. Measure waiting on Ranch as well as Lark, empty seconds on the third lane and gaps between merges. A roundabout at Ranch could let drivers use gaps during today's red phase, but circulating traffic still takes priority. Replacing Paddock/Lark alone would move more drivers into the already full link. Advancing more departures alone risks growing the queue. No roundabout or timing experiment has been applied.

### Method

A local TrafficBench simulation probe used the Meadowbrook-2 world, seed 197, 5,000 ambient, normal mixed fleet and household schedule, 0.78 corridor demand and a 129-tick warmup. It followed driver ID and trip generation, recording actual connector entries, first road routes and one-second approach observations. No Director or moving player after warmup. This isolates background demand and does not reconstruct the exact interactive drive. Times exclude warmup. Local evidence is in `Logs/PairTrace`. The scheduled cohort includes each registered Meadowbrook household's first outbound road trip only. Ambient counts exclude warmup and use the recorded origin of the initial route.
