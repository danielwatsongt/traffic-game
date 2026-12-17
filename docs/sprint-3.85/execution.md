# Green Means Go · planning session

17 Dec 2026 · traffic-game · detached origin/main ec53aaf · #118, #119, #127, #121, #133, #126. Approval pending. No implementation, feature branch, commit, issue change or Windows build. Superseded issues are context only. #81 stays separate.

## Shared control for #119 and #126

Breakwater v2 419f14bcd2942cf8, default world, 404 nodes, 1,356 lanes. Release net8.0 TrafficBench, Director off, mixed fleet and default parking wave, concurrent processes. Run once per seed and target using `--breakwater --active-matrix TARGET --traffic-seed SEED --seconds 600 --drain-seconds 120 --trace-lanes 1317,908`. Warm 600 ticks then 12,000 measured ticks. Every tick had the requested ambient population. Scheduled drivers actually on roads are extra. Parked, pending and displaced excluded. No invalid motion samples. All six maintained real time. Concurrent headless timing is not Windows player performance.

| Seed | Ambient | Median active | Trips | Narrows / express exits | Max hold s | Active at cut / +120 s | Still held >120 s | Step p95 ms | Motion hash |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
|197|3000|3154|2488|368 / 40|141.6|3322 / 2989|0|1.90|8c6e219087203388|
|311|3000|3146|2480|375 / 38|143.1|3331 / 2980|8|1.97|cf84f211e2dc1829|
|197|5000|5154|3368|559 / 66|239.4|5337 / 4952|34|3.33|a09132916a9d7b8e|
|311|5000|5145|3339|576 / 50|193.9|5330 / 4955|41|3.41|b6bcf96082f4bd1b|
|197|10000|10145|5007|902 / 99|590.6|10332 / 9748|187|8.10|6d544399fc0e279b|
|311|10000|10140|4930|920 / 94|402.2|10320 / 9762|124|8.53|3e26a0ba584a7e44|

[Stop and crossing counts](baseline.csv) use the existing ActiveMatrix loop with temporary post-step counters outside timed steps. Simulation source untouched. Local observer, raw TSVs, legacy.txt and crown.txt in Logs/Observe. Keep ActiveMatrix.cs there for matched final collection. Each TSV row records lane, from, to, road, name, side, class, control, arrivals, entries into connector, occupancy ticks, stopped ticks, peak individual stopped ticks, permitted queued ticks, subset with no lane entry for 80 ticks, reason counts and legal exits. Verified 1,356 rows and stop reason sums for each run. Speed below 0.25 m/s defines stopped. CSV lists selected reasons only. Individual holds can include warmup. The green screen counts stopped vehicles within 10 m of the lane end with a permitted next movement. It can include legitimate conflicts, start-up, trailers and spillback. It does not measure recoverable signal seconds.

Approach arrivals count new drivers/trips and transitions onto the directed link (from, to), excluding initial occupants and lateral shifts. Crossings count actual connector entries, not completions. Mid-link destinations, parallel roads and end queues can affect differences. Check stop time and local traces alongside counts. For example West 3→188 had just one arrival, one entry and zero stopped time at 5k seed 197. Low output there alone warrants no change.

## Bottlenecks

At 5k across both seeds, ranked by mean stopped vehicle-seconds per run. Rates per simulated minute.

| Approach | Arrivals | Crossings | Stopped s | Permitted stopped s after 4 s without entry |
|---|---:|---:|---:|---:|
|Airport 6→205, yield|11.50|3.35|19081|0 (unsigned)|
|Crown 379→73, signal|12.90|8.35|18303|458|
|Exit 4 Perimeter off 257→3, signal|4.90|2.05|15763|215|
|Crown 73→74, signal|8.30|6.25|15323|523|
|Crown 44→45, yield|10.75|7.35|14002|0 (unsigned)|

Node 73 led junction stop time at both 5k and 10k. At 10k High 91→73 saw 14.3 arrivals and 6.35 crossings/min. At Produce 407 seed 197, 20 arrivals, two entries and a 590.6 s hold with 569.45 vehicle-s attributed to approach priority. Seed 311 saw 35 arrivals and 16 entries. Trace gap refusal before changing priority. Perimeter 935 and 1060 both feed 1062 then 1064, which feeds Exit 4. Both seeds had >380 s holds on 935 and 1060. Adjacent 1061 had five crossings and zero stop time at 10k seed 197, but cannot take Exit 4 directly. Check turn demand, safe redistribution and downstream discharge together. Retain 1317 and 908 from [Layover](../sprint-3.75/acceptance.md) for later-onset queues. A short release cannot prove a permanent deadlock or complete drain.

## Findings and proposed sequence for approval

1. Preserve the existing behavior that works. Regional --sprint-2 --intersection-review passed. A local copy of IntersectionReview using actual Crown 210→216, 211→217 and 212→218 individually with clear exits, 6.05 m starting spacing and identical drivers gave the same result on all three. First five exceeded 0.25 m/s at 0.10, 0.60, 1.25, 1.95, 2.70 s from the green fixture start. Ten entered in 20 s, mean headway 1.89 s, six simultaneously on the connector. This is a preselected queue, not a naturally formed mixed queue. Follow already scales spacing with speed. SurfaceConflict already exempts ordinary same-path followers. Following gap accounts for 82% of 5k stopped time, but identifies the immediate leader only. First lock in a naturally formed five-car red-to-green queue, then 20 cars under uninterrupted permission. Record throttle, motion, entry, exit, braking and clearance. Treat 40–50 s as a tuning reference. Trace the front blocker in these fixtures before modifying Follow.

2. #127 and #133 share movement legality. Breakwater.At defaults to Yield. TrafficPriority.RequiresStop does not mandate a dwell there. SurfaceFlow.IsSurfaceJunction still treats a seam as a box. Milk 112→113→114 is a two-neighbor example. MovementsConflict(424,426,427,425) is true. At 5k seed 197 those approaches lost 748 s combined to priority and connector reservation alone. Inspect actual swept clearance before allowing simultaneous traffic. 76 two-neighbor yield nodes are candidates, not automatic exemptions. RoadNetwork.LegalMovement falls back to permissive connections. 83 multi-lane local, collector or arterial approaches allow a return to the preceding node from every lane. Airport 742 and 743 each allow the same six exits including both reverse lanes. BreakwaterSignals boards follow Street.OneWay, which can also describe one carriageway of a divided road. Audit paired directions before changing signs.

   At bake time classify continuity by actual arms, alignment, lane correspondence and hazards. Keep the existing graph, physical curves, parking anchors and IDs where possible. Carry safe through motion over seams, correcting overlapping paths first. Derive legal through, shared, turn, dual and exceptional return movements once. Respect express masks, pockets, real one-way roads, dead ends and service access. Have controls, signs, arrows, GPS and NPCs consume the same permissions. Graph-check destinations, turn conflicts, markings and physical paths. Preserve rail and pedestrian holds even on continuous links. Unsigned clear crossings yield without dwell. Keep signed stops and priority. Review Airport for arterial priority versus signal only after measuring residual crossing demand, opposing turns, sight lines and geometry. No blanket threshold or runtime switching.

3. #133 and #121 meet at the receiving lane. TrafficRouting.Find already searches nodes but stores a single lane per step. Traffic.NextLane favors same side, DiamondReceivingLane keeps a clear preferred lane and TryLaneChange uses immediate acceleration benefit. LaneForPocket can return the current lane, suppressing optional moves inside the 260 m preparation zone. At Crown 75→74 the 5k entry split was 35/5/54 over both seeds. Check eligible demand before calling a lane spare. Retain the directed road sequence and use existing legal transitions and lane changes to resolve a short feasible prefix. Score reachable choices by queues, storage, safe gaps, vehicle restrictions and next required turn. Prefer staying put on ties and retain cooldowns. Allow safe changes after single-lane ramp entries. Keep deterministic traits. Validate cached paths after tightening permissions. Navigation.AlignLeg tries to regain the original departure lane. Generalize the existing freeway-only FollowFreeway fallback to reconnect an interchangeable legal suffix before RouteRevision changes. Test ordinary lateral shifts, genuine closures and misses, exact parking door, route offers, honest/reported costs and barrier constraints.

4. #121 mixed queues. SurfaceFlow reserves committed approaches and checks whole swept paths until connector completion. RoadNetwork.SweptPath extends 11 m each side on regional surface roads. Different turns from one lane and turning rigs are conservative. First remove false conflicts from bad movements. Where measured waits remain, release only cleared conflict portions after the rear passes, keep safe following, receiving space and short-link trailer protection. Compare conflicting arrival and clearance times at priority roads and merges. Avoid granting priority to a blocked exit. Test competing and compatible streams, blocked then reopened exits, short connected links, freight, rail, pedestrians, fairness and no overlap. Trace repeated waits through the downstream leader to distinguish starvation from true cycles. Change signal splits or offsets only for residual usable green loss, preserving amber, all-red and protected phases.

5. #126 one final matched matrix using identical inputs and counters. Compare trips, holds, stop reasons, lanes, crossings, freeway use and viable route alternatives. Continue selected drains to clearance or diagnose every persistent wait. Include longer commuter-wave coverage for late failures, deterministic replay, identity checks, existing TrafficBench, EditMode and PlayMode tests, Director-enabled smoke and sustained Windows frame/step performance. Compare Freeway and Backroads drives under the same conditions and hand off a preserved 2564 × 990 playable build immediately for owner QA. No demand change within the comparison, widening, artificial clearing, geography, powers or campaign changes. Record any justified demand experiment separately.

After approval create one epic branch, persist approved scope here, commit logically and update issues. Ready-for-review PR with Closes #118 and individual closing references for #119, #127, #121, #133 and #126. No merge without owner approval.

## Session checkpoint

Session 01a285da-558f-7e53-ab06-549d5d6cb950, gpt-6.3-astra high, persistent setting unavailable, codex-cli 0.178.0. Local session metadata 13:13:28–13:20:39 PST (431 s through snapshot). Cumulative tokens input 1,931,575 including cached 1,859,659, output 10,199 including reasoning 393, total 1,941,774. Weekly account utilization 53%, reset 22 Dec 2026 10:34:45 PST. Five-hour snapshot and reset unavailable. Next action awaits owner plan approval.

## Approved execution · 17 Dec 2026

Owner approved the above sequence. Branch epic/118-green-means-go. Include #135 after flow fixes, time-boxed to one downtown corridor, one matched comparison of existing phases and a travel-time offset, with no more than 15 minutes of investigation. Adopt only for material benefit without cross-street, safety or fairness regression. First checkpoint #119 above.

13:32 PST · c230188 queue fixtures passed at 2.8 s for fifth launch and 37.4 s for 20 entries. 71 two-way continuations identified. Milk apex separation measured 1.99 m before correcting outline-clipped handles and 3.50 m afterwards. 45,536 parking pairs and four missed exits passed after retaining inside returns at one-way traps. Terminal loop at Airport has two skew arms crossing the two-lane 50 km/h arterial, with a second competing Airport arm, poor view of approaching traffic across the skew and high measured pressure. Test a fixed signal here. Guide audit passed all 31 heads groups. Next integrate lane choice and retest.
