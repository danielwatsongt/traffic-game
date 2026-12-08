# Sprint 2 intersection throughput

Run the matched scenarios on the baked regional network with `dotnet run --project Tools/TrafficBench -c Release -- --sprint-2 --intersection-review`. The comparison uses the same harness and seed 197 against PR #33's previous head, `f702a7c`. The fixtures use preselected movements, stationary queues at the hold line, and clear receiving lanes unless stated otherwise.

The old gate required 11.4 m of connector clearance between same-path vehicles, imposed a fixed 8 m/s surface connector target, and applied lane-boundary truncation to entry speed. Signal admission separately waited for receiving-lane mouth clearance and gave turners precedence through independent yield checks that could block both movements. In the matched baseline, the two conflicting turns made no entries in 20 seconds and the four-way stop stayed empty for 55.75 seconds with traffic waiting. A trace showed that approach priority repeatedly changed after the first pair began moving. Each lost grant brought the pair to a halt again, so they crept the 5.5 m from the hold line to the connector at roughly 0.10 m/s.

Surface lane heads now compete only with geometrically conflicting movements. A vehicle that passes its hold line retains clearance through the approach to the connector. Crossings release naturally as vehicles leave, and an aged eligible conflicting movement can let an active stream drain. Approved followers on the same path use speed-dependent spacing across both lane boundaries. Receiving space accounts for queued, moving, and already committed traffic. The stop dwell is 0.8 seconds at the line.

| Fixture | Previous model | Revised model |
| --- | --- | --- |
| Saturated single lane, first 20 s of green | 5 entries / 3 exits, 4.00 s mean headway | 10 entries / 8 exits, 1.83 s mean headway |
| Saturated three lanes, first 20 s of green | 5 entries / 3 exits per lane | 10 entries / 8 exits per lane, all three lanes concurrent |
| Opposing through, first 20 s of green | 2 and 4 entries | 10 entries and 8 exits per direction, both directions concurrent |
| Compatible turns, first 20 s of green | 2 entries per movement | 9 entries / 5 exits per movement, both movements concurrent |
| Conflicting turns, first 20 s of green | Neither turn entered | Both turns entered, with zero simultaneous conflicting occupancy. First entries at 2.00 and 17.10 s |
| Clear green, one vehicle | 19.17 m/s approach, 7.49 m/s minimum | 19.17 m/s throughout |
| Four-way stop, 100 s sustained | 5 entries per approach, longest queued idle 55.75 s | 12 entries per approach, 8.30 s mean per-approach headway, longest queued idle 2.80 s |
| Blocked exit, first 8 s obstructed | Zero entries while blocked, first entry 2.35 s after reopening | Zero entries while blocked, first entry 2.00 s after reopening, six entries through 20 s |
| Diamond off-ramp, first 18 s of green | 3 entries / 2 exits, 6.33 s mean headway | 7 entries / 6 exits, 2.29 s mean headway |

Startup for a standing arterial queue was 0.05 s to begin discharging and 2.00 s from green to the first connector entry. Each tested straight-through connector held up to three vehicles simultaneously. The minimum measured center-to-center spacing during that discharge was 17.16 m. The first 20 seconds yielded 1,800 entries per lane per hour of green on the matched arterial fixture. Entry counts measure service at the connector mouth. Exit counts exclude vehicles still traversing at the measurement cutoff.

Matched freeway review metrics and speed traces were identical outside the off-ramp cases, where the receiving surface traffic uses the new logic. The D3 northeast zipper still discharged 20 vehicles/minute under sustained demand, evenly split across the two feeders, with 24 vehicles/minute on the independent inner lane.

The 180-second Medium and Heavy model audits reported zero illegal transitions, jumps or heading deviations. The overlap audit remained open on both revisions. Its first overlap reproduced at 0.6 seconds with the same two vehicles on lane 685. Consecutive overlap samples changed from 3,357 to 2,999 at Medium and 4,600 to 4,517 at Heavy. These network runs do not establish that all vehicle overlaps or sources of gridlock are resolved.
