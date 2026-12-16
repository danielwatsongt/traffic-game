# Signals · #80 and #92

## Why the early request failed

Owner seed 197, Freeway. The saved Sprint 3 trace starts at traffic tick 279. Events 253–256 place the player on lane 507 at 103 m at t5350, reserve J18 lane 372 for t5896, record failure at t5401, then report **Entered road** on lane 511 at t5404. The t5401 failure was the exact-lane membership check. The original code at b94037c supports this conclusion by elimination.

- Timeout is not possible that early. Before the boundary, Signals.cs has only three failure paths.
- The four consecutive valid matches required by CommuteSensor to enter lane 511 at t5404 include t5401. A negative player lane would have reset confirmation. BlockedJunctions has no production writer in that revision.
- That leaves nonempty lookahead missing lane 372. The old Director advances existing effects before refreshing sensors. At t5401 it is testing the prior lookahead. Three other failures at t5521, t5761 and t5841 also fall one tick after a 40-tick sample boundary.

In a separate zero-traffic b94037c survey at that lane and station, lane 372 was the 12th entry in the flattened Freeway forecast. Changes to lane sequences can move it outside the horizon. The trace lacks per-tick lanes, traffic and route samples. It cannot tell us which alternate sequence displaced the lane. The current fixture exercises the transition and original tick offsets, with a fresh GPS and zero ambient traffic. It does not force the same signal choice.

## Regression checks

Run `dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --signal-checks`. The fixture covers phase sequencing, extending warnings, observed GPS delay, amber stopping and clearance, Gary with a stopping follower, the seed 197 transition, temporary match loss, same-approach lane changes, a genuine departure, blocked and competing requests, delayed and repeated latches, actual overlap with lost green and deterministic replay. The warning uses the fastest approach at the junction, clamped to 2.5–5 s. The optional Traffic constructor argument adds up to two seconds within that bound. All-red gaps and the cycle length stay fixed. Amber consumes part of green and a split clamp protects at least eight seconds of through green.

Matched Release `--sprint-2 --intersection-review` against 1491d95 at J23 retained 10 entries / 8 exits per through lane and 1.83 s mean headway. The diamond retained 7 / 6. Compatible turn lane 39 entered 8 instead of 9 and exited 5 in both. The blocked-exit test admitted 5 instead of 6 and exited 3 in both. These short fixtures measure service in their own observation windows. Use the regional endurance runs to assess longer queues. Windows lamp readability and owner driving validation remain separate.
