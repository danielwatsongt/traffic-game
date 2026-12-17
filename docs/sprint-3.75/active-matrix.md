# Breakwater • active traffic engineering runs

17 December 2026 · Sprint 3.75 · #94 #103 #110 #111

For the later Station, Yard and Layover follow-up, see [construction acceptance](acceptance.md). See the [matched one-hour matrix](#matched-402-node-snapshot) and [404-node follow-up](#404-node-follow-up-at-eb416f1) for the latest runs in this report. They measure traffic-step performance. Windows player QA is separate.

## First ten-minute matrix without a parking schedule

Early engineering checkpoint on the evolving 395-node, 1,332-lane (679.9 lane-km) district bake, after the articulated freight work at a5fbdd2, before the full parking wave integration. Simulation source fingerprint `532afb1ebbdeacbeeb9dc966f9e8b1d893f560689176a73413946be3aba18cc6` is SHA-256 over each sorted .cs filename, a NUL byte and file text normalized to UTF-8 and LF. The player and GPU were absent from the timing. No Windows or full epic pass inferred.

Release TrafficBench on a Ryzen 9 5950X, .NET 8 target. Each seed ran as a separate simultaneous process, with the editor/build workload on the same machine, so the timings include contention. Director off, mixed fleet enabled. Warm 600 traffic ticks then disable initial fill. Measure 12,000 steps at 20 Hz. The table counts drivers moving or queued on roads and connectors, excluding parked bodies, reservations, pending requests and displaced bodies. All nine runs held the requested population on every measured tick. This fixture had no parking schedule active. The one-minute release observation sets the ambient target to zero and preserves every car's route. It is too short to establish full clearance.

| Seed | Active | Mean moving / queued | Step p50 / p95 / p99 ms | Rate | Trips | Narrows / express exits | Longest stop s | Active after release | Hash before release |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 197 | 3000 | 2564.5 / 435.5 | 1.67/2.35/3.01 | 27.94x | 2561 | 366 / 41 | 617.0 | 2813 | `b01379496e570963` |
| 197 | 5000 | 4024.1 / 975.9 | 3.14/4.77/6.36 | 14.58x | 3592 | 568 / 68 | 617.0 | 4763 | `821f35d8a7cdf87e` |
| 197 | 10000 | 7423.7 / 2576.3 | 9.29/14.15/18.06 | 5.09x | 5152 | 935 / 100 | 617.0 | 9694 | `2ff33e2c53e2630a` |
| 311 | 3000 | 2546.4 / 453.6 | 1.70/2.47/3.13 | 27.29x | 2599 | 339 / 53 | 607.0 | 2817 | `a402288a5b9d156e` |
| 311 | 5000 | 4025.3 / 974.7 | 3.14/4.76/6.26 | 14.66x | 3622 | 548 / 69 | 609.6 | 4786 | `cb3f13f1fc81b7b1` |
| 311 | 10000 | 7342.7 / 2657.3 | 9.24/13.94/17.86 | 5.12x | 5171 | 923 / 96 | 598.5 | 9672 | `c02659c55af6389e` |
| 509 | 3000 | 2582.5 / 417.5 | 1.66/2.51/3.14 | 27.65x | 2573 | 402 / 40 | 616.2 | 2791 | `ddfcd791f1ab3bc7` |
| 509 | 5000 | 4030.6 / 969.4 | 3.03/4.49/5.74 | 15.27x | 3703 | 568 / 59 | 616.2 | 4760 | `eadb7d5c4d2003ea` |
| 509 | 10000 | 7524.8 / 2475.2 | 8.56/12.98/16.39 | 5.53x | 5083 | 992 / 96 | 595.4 | 9660 | `8a8cec91aab55975` |

A 10k travel-time problem remains at the priority intersection by Cartwheel. In particular, the 197 lead on Produce waited 617 simulated seconds. At 5k on 311 the retail approach had a stop exceeding 600 seconds. A real-time tick rate does not prove that any given movement will discharge. The matrix checks nonfinite station/speed and explicit illegal turns. Separate footprint, physical support, rail, fleet, parking, release and owner-drive validation remain necessary.

## What changed

- The pre-sprint control at 10k requested reached only 5,680 after warmup. A 60 s mixed run fell to 5,535 active. The old admission loop depleted its own bound, and constrained origins saturated. Breakwater uses bounded admission retries, outbound shop, employment and freight journeys, and only legitimate hidden origin starts after warmup. Before the final attempt adjustment one 600 s test missed the target by two drivers for one tick. That run failed the occupancy check.
- NPC A* reuses heap and predecessor space for each simulation. Tie order matches the baseline graph. Exact projection uses conservative bounds for long lane geometries. An isolated Mono probe at 10k on an earlier bake measured 28.21 → 18.14 ms average per step for the projection change with matching final movement checksum. This probe used the standalone 32-bit Mono runtime and a 150-tick interval after warmup. It is useful for relative comparisons only.
- The previous collision screen found persistent overlaps at Golf/Marina and Foundry/Parkway. Following geometry changes, the 395-node 10k ordinary-car endurance screen passed 120 s with zero heading, jump, overlap or illegal samples. This predates freight integration. A separate 60 s replay repeated identical hashes at all three densities before freight integration.
- Priority checks confirm both stop-controlled store turns took 57 ticks to enter when free and 440 ticks with opposing platoons, with arterial through vehicles continuing. Replay repeated both times. Eleven circle approaches yielded to circulating traffic and cleared. The checks also inspect all 14 circulating lanes.

## Reproduction on the current tree

```powershell
dotnet build Tools/TrafficBench -c Release
$bench = 'Tools/TrafficBench/bin/Release/net8.0/TrafficBench.dll'
dotnet $bench --sprint-2 --matrix-checks
dotnet $bench --breakwater --matrix-checks
dotnet $bench --breakwater --priority-checks
foreach ($seed in 197,311,509) {
    dotnet $bench --breakwater --active-matrix 10000 5000 3000 --traffic-seed $seed --seconds 600 --drain-seconds 60 --no-parking
}
```

Add `--replay` for a second run and hash comparison in the same process. Use a pinned simulation revision when comparing hashes. Limits and density checks apply to the measured interval. The optional drain stage prints the active remainder and counts of long-stopped vehicles. Its numbers are diagnostic. Use `--endurance 3000 5000 10000 --endurance-seconds 3600` for the separate full ordinary-car physical continuity suite and `--freight-checks` for articulated traffic. The 1k, 400 and other small fixtures only reproduce isolated behavior.

## Subsequent changes and regression controls

The headless matrix now starts actual parking visits by default. Use `--no-parking` only to isolate a difference against the earlier test. A visit cannot be scored as an ambient driver. The road count rises on a physical handoff and decreases on parking or retirement. The per-tick minimum of ambient traffic alone must meet the nominal target. Handoff tests cover one occupied mouth per exit, a failed gap, cancellation, displaced traffic, both directions of ownership transfer and identity preservation.

A wave diagnostic with 400 ambient drivers and 1,000 physical parked drivers requested over 300 s released all 1,000 cars by 4,211 s. At the end 515 were on the road including 115 extra active visitors. An independent ordinary schedule with 400 ambient over 1,800 s recorded 868 departures, 120 parking arrivals, 33 home returns and five retries. These runs exercise the parking handoff at a low road load. The wave result measures time to the last garage exit and does not imply that the last trip finished. The earlier immediate hold at the garage throat was a second car claiming an already-used gap. Each mouth now has an exclusive reservation until transfer or cancellation.

The 10k mixed decision/motion hot-loop revision preserved the exact 120 s baseline on a 680.1 lane-km development bake, with state hashes `2ec4ac596a4a4e9b` at 10k and `c59870019bcdd704` at 3k before the subsequent articulated claim fix. The 10k measured managed allocation rate dropped from 125,581 to 18,785 bytes per traffic tick. A turning freight vehicle could subsequently reject its own selected movement. Surface reservations now ignore self when checking a turn sweep. The long-wait side-street detour now binds the immediate legal right turn as well as updating the onward route. Check waiting times on each new build.

**Windows timing caveat.** The Terraces, Rail, Decks, Commutes and Crown audit logs started the wall timer *before* the 600-tick warmup. Do not divide simulated duration by those wall totals to report stable play rate. In the 30 s Crown audit, 10,000 ambient plus six scheduled cars were active at the last sample. Mean traffic step was 21.985 ms and p95 frame time was 32.40 ms. The 37.9 s total included setup. Use post-preparation play time for future rate comparisons. The local Unity 6000.6.12f1 installation only had Mono Windows player modules during this investigation.

## One-hour scheduled-traffic matrix

Pinned headless snapshot during construction at 67a94c8 plus the lane-choice and movement optimization, updated district/parking code and articulated-claim changes. Navigation, PlayerRouting, RouteGuidance, NavigationRecovery and RouteOffers were held at 67a94c8 while a new player destination API was under development. The simulation fingerprint is `ba5c14a1de2ddd0edf1f03e16ca4b829d06ff2e2794c01f80e96bdfc82dbdee6` as defined above. These tests do not instantiate player GPS or rendering. All targets run concurrently in separate processes with the same seed and 779 parked drivers before departures. Timing includes host contention.

```powershell
dotnet $bench --breakwater --active-matrix 3000 5000 10000 --seconds 3600 --traffic-seed 197 --drain-seconds 180
dotnet $bench --breakwater --active-matrix 3000 5000 10000 --seconds 60 --traffic-seed 197 --replay
```

### Scheduled outcomes

The 60 s repetitions matched every road state and gate-phase checksum recorded by the benchmark. The measured occupancy was at least 3,000, 5,000 and 10,000 ambient drivers on all 1,200 ticks per repetition. Corresponding hashes were `b8191b7406e9db72`, `b96ac75c737b0216` and `236ad133e11e10be`. The checksum includes parking inventory counts but excludes individual sleeping transforms. It does not establish full geometric or rendering parity.

| Ambient target | Sim seconds sampled | Min ambient | Scheduled on road at sample | Facility departures / arrivals | Completed journeys | Stopped at sample |
|---:|---:|---:|---:|---:|---:|---:|
| 3000 | 600 | 3000 | 180 | 194 / 6 | 2657 | 827 |
| 3000 | 3600 | 3000 | 101 | 901 / 215 | 10909 | 1119 |
| 5000 | 600 | 5000 | 181 | 189 / 2 | 3730 | 1688 |
| 5000 | 3600 | 5000 | 164 | 846 / 185 | 12916 | 2284 |
| 10000 | 600 | 10000 | 187 | 187 / 0 | 5439 | 4051 |
| 10000 | 3600 | 10000 | 362 | 768 / 80 | 15445 | 4848 |

| Target | Ticks at ambient target | Scheduled min / median / max | Step p50 / p95 / p99 ms | Rate | Longest stop s | Exits Narrows / express | After 180 s, active / stopped >120 s | Hash |
|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 3000 | 72000/72000 | 0/206/387 | 1.92/2.37/3.22 | 25.32x | 1598.8 | 1552 / 148 | 2654 / 54 | `bfdac66ee14ee261` |
| 5000 | 72000/72000 | 0/279/443 | 3.28/4.58/5.84 | 14.48x | 3580.8 | 2177 / 195 | 4664 / 573 | `5c4a9b1aa8f9b6c3` |
| 10000 | 72000/72000 | 0/448/551 | 7.29/10.85/14.49 | 6.42x | 3586.9 | 2922 / 224 | 9712 / 1280 | `b44196d2be6dd272` |

**Flow review.** Longest stop is measured in the traffic model, not time lost by a player. The lines below are examples of non-following holds remaining at the peak cutoff before demand release. These deserve a separate investigation even when throughput and population checks pass.

```text
3000 active target
waiting 1254.3s 10698 Ash 47->-1 Physical obstacle blocker -1
waiting 1236.6s 10766 Ash 47->-1 Physical obstacle blocker -1
waiting 508.9s 291 Market 45->47 Downstream occupied blocker 10767
waiting 355.4s 9872 C clover loop -1/1 317 898->1317 Following through taper blocker -1
waiting 137.3s 7568 Cloverleaf distributor 1319->1321 Yielding at congested merge blocker 7524
5000 active target
waiting 3580.8s 6170 Juniper 0 448->-1 Physical obstacle blocker -1
waiting 2728.1s 7474 Oaks 3 634->-1 Physical obstacle blocker -1
waiting 2698.1s 9262 Ranch 558->-1 Physical obstacle blocker -1
waiting 2405.9s 10538 Juniper 2 494->-1 Physical obstacle blocker -1
waiting 2405.4s 10233 Juniper 2 494->-1 Physical obstacle blocker -1
10000 active target
waiting 3586.9s 4956 Oaks 2 609->-1 Physical obstacle blocker -1
waiting 3572.1s 8593 Oaks 2 609->-1 Physical obstacle blocker -1
waiting 3173.3s 11538 Ranch 558->-1 Physical obstacle blocker -1
waiting 3012.9s 194 Bench 1 502->-1 Physical obstacle blocker -1
waiting 3012.1s 14988 Bench 1 502->-1 Physical obstacle blocker -1
```

### Follow-up after the curb and apartment adjustments

The initial one-hour run exposed a specific sidewalk-to-road deadlock. A driver waiting for a gap while still in a curb bay was marked as a lane obstacle before committing. A following car on Juniper 0 stopped 6.52 m behind the departure point. The parked car still needed 8 m of space and could never leave. An independent replay also reproduced this at Ash. The revised obstruction starts after commitment. This follow-up uses the intermediate 397-node, 1,336-lane bake with 864 initially parked vehicles. It predates the change to finish committed handoffs when new supply is stopped. Simulation fingerprint `6680b9929500430a5761920b648c80cc628e82d5c9f8ae07ac9002de2f6a4929`.

| Ambient | Sim seconds after warmup | At ambient target | Scheduled peak | p95 / p99 ms | Step rate | Mean moving / queued | Slowest stop s | Trips ended | Facility exits / arrivals / returns | Hash |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 3000 | 3600 | 72000/72000 | 473 | 2.36/3.19 | 24.61x | 2265.3 / 1015.9 | 1700.1 | 10232 | 970 / 186 / 67 | `bbfe6334a93ac5b1` |
| 5000 | 3600 | 72000/72000 | 558 | 4.18/5.57 | 14.21x | 3153.0 / 2217.1 | 2554.6 | 11590 | 909 / 119 / 37 | `9ac220d21a546cbc` |
| 10000 | 600 | 12000/12000 | 206 | 11.07/14.20 | 5.88x | 7188.2 / 2910.2 | 378.1 | 4988 | 211 / 5 / 0 | `11e8219a132fe85e` |

## Repeating the hour with apartment departures

**Remaining issue found on the previous bake.** Probe 518 showed a car leaving a driveway with a stationary rig 11.607 m behind it. A car leaving a sports field on Ranch 558 saw the same problem at 12.540 m. Both started under the old fixed 8 m gate. Final transfer required at least 12.7 m for the 17 m tractor/trailer and 4.4 m passenger car. The physical obstruction stopped the rig before the gap opened. Revision fbe9008 checks the actual length pair with braking and launch distance before the manoeuvre starts. The admission test covers a stationary truck, moving truck and ordinary car. A separate change allows a committed departure to finish during a demand drain. Subsequent builds still need long-run clearance checks.

### Matched 402-node snapshot

The next run used 1,348 lanes, 680.1 lane-km and 1,248 vehicles in initial parking inventory, including apartments. These were compiled together during construction after 6275d83 and before 8b56f4a. Every simulation file matched commit `6275d83` except `Breakwater.cs` and `BreakwaterDistricts.cs`, which matched `8e6b0f2`. Use both of those file versions in an isolated copy of `6275d83` for reproduction. The matrix harness itself matched `6275d83`. Simulation fingerprint `ff8f7c8811c0cff2348a41bd74566eb89d95f3a2ab5435f1c9e909833dfc8582`. Same hardware, 600 warmup ticks, world and traffic seed 197, Director disabled, parking enabled. Each density ran in a separate process. Windows player checks and shorter diagnostic runs overlapped. Report the measured timings as contended headless observations. Their p95 and p99 refer to a single traffic step, not a Windows frame.

```powershell
foreach ($target in 3000, 5000, 10000) {
    dotnet $bench --breakwater --active-matrix $target --seconds 3600 --drain-seconds 300 --traffic-seed 197
}
```

| Target | Peak samples at or above ambient target | Scheduled on road min / median / max | Completed journeys | Route repairs incl warmup | Step p50 / p95 / p99 ms | Step rate | Checksum before drain |
|---:|---:|---:|---:|---:|---:|---:|---|
| 3000 | 72000/72000 | 0/603/829 | 9566 | 1464 | 3.13/5.29/6.47 | 14.83x | `95b68946a18048e5` |
| 5000 | 72000/72000 | 0/763/927 | 11634 | 2388 | 5.57/8.76/10.60 | 8.56x | `cec93f4a93fac7d0` |
| 10000 | 72000/72000 | 0/894/992 | 14193 | 7392 | 12.52/18.03/22.31 | 3.92x | `981ee743d11ca297` |

| Target | Ambient min / max | Parked | Pending | Mean moving / queued | Rejected ambient starts | Peak / final simulation debt ms |
|---:|---:|---:|---:|---:|---:|---:|
| 3000 | 3000/3000 | 235 | 0 | 2343.7 / 1197.2 | 7120 | 0.0/0.0 |
| 5000 | 5000/5000 | 168 | 0 | 3293.1 / 2346.6 | 13828 | 6.9/0.0 |
| 10000 | 10000/10000 | 131 | 0 | 5721.9 / 4998.0 | 51145 | 28.2/0.0 |

Parked and pending are end-of-peak readings. Rejected starts include blocked placement attempts, including warmup. These attempts never count toward the active census. Debt measures accumulated time above the 50 ms traffic-step budget with subsequent recovery. It excludes graphics, player physics and audit overhead.

Each cell below gives journeys completed during the preceding ten minutes and extra active scheduled drivers at the sample. Scheduled traffic always comes from physical departures.

| Target | 600 s | 1200 s | 1800 s | 2400 s | 3000 s | 3600 s |
|---:|---:|---:|---:|---:|---:|---:|
| 3000 | 2354 / +324 | 1709 / +580 | 1569 / +819 | 1394 / +668 | 1285 / +603 | 1255 / +498 |
| 5000 | 3314 / +336 | 1906 / +633 | 1689 / +915 | 1645 / +834 | 1631 / +778 | 1449 / +692 |
| 10000 | 4868 / +321 | 2306 / +637 | 1777 / +979 | 1663 / +991 | 1754 / +976 | 1825 / +867 |

| Target | Peak cut active / stopped | After 300 s active / stopped >120 s | Narrows exits | Express exits | Facility departures / arrivals / home | Longest stop s | Invalid movement samples |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 3000 | 3498 / 1332 | 2775 / 41 | 1617 | 146 | 1440 / 420 / 78 | 1529.7 | 0 |
| 5000 | 5692 / 2777 | 4893 / 404 | 2185 | 162 | 1314 / 230 / 26 | 1582.5 | 0 |
| 10000 | 10867 / 5572 | 10002 / 939 | 2857 | 218 | 1198 / 80 / 3 | 2050.3 | 0 |

The initial stopped count includes all cars below 0.25 m/s at the end of the peak. The post-release stopped count is the stricter >120 s subset. Do not subtract those two figures. Completed journeys exclude warmup. Invalid samples cover motion finiteness and illegal connector bindings. This screen cannot detect every geometric collision.

### Holds at the peak cutoff

```text
3000 target
waiting 921.4s 526 Spine 1191->-1 Waiting for route blocker -1
waiting 866.8s 694 Spine 1241->-1 Waiting for route blocker -1
5000 target
waiting 1348.4s 3375 C direct 1/1 313 904->1331 Following through taper blocker -1
waiting 1318.6s 7946 Cloverleaf distributor 1303->904 Receiving lane traffic blocker 7999
waiting 1317.2s 8391 Cloverleaf distributor 1303->904 Following through taper blocker 10146
waiting 1316.1s 8248 Cloverleaf distributor 1303->904 Following through taper blocker 8391
waiting 1314.6s 8680 Cloverleaf distributor 1303->904 Following through taper blocker 8248
10000 target
waiting 650.4s 9591 Perimeter 1023->1026 Receiving lane traffic blocker 2310
waiting 649.0s 12237 Perimeter 1023->1026 Following through taper blocker 9591
waiting 647.7s 5491 Perimeter 1023->1026 Following through taper blocker 12237
waiting 646.0s 14488 Perimeter 1023->1026 Following through taper blocker 5491
waiting 644.2s 11211 Perimeter 1023->1026 Following through taper blocker 14488
```

### What the follow-up tests establish

- The 402-node parallel runs held the exact requested ambient populations. Traffic continued to finish trips in every ten-minute interval, even with real scheduled departures above those populations. The last interval at 10k still finished 1,825 journeys. The long tail remains substantial. A 300 s reduction in demand left 939 vehicles stopped over two minutes at 10k. This evidence cannot establish eventual recovery at every junction.
- At Bay 93 a household was stopped precisely at the G3 Civic parking approach while cars on other garage floors were descending. The later entry-court change at `8e6b0f2` separates these movements. Treat the earlier “Occupied crossing” label as ambiguous because it covered the parking approach limit too.
- At Spine 1191 and 1241 two reservation holders had missed the last off-ramp. They reached an outbound external node with no legal successor and could neither retire nor park. Revision `9a7d0e7` permits a household with a reservation and no surviving ordinary route to take the physical boundary return. The turn still requires the designated lane. All four isolated missed-final-exit fixtures traversed both pieces of the return with their original reservation intact. None of 45,536 routine facility routes used it.
- At the cloverleaf a tractor stayed 13.5 m back from the mouth of the 128.47 m taper on 904 while cars on the 144.00 m taper kept taking the next slot. In `eb416f1` two queued fronts compare effective distances to their shared receiving lane where taper lengths differ by more than a car. Safety remains subject to the ordinary gap check. In five creeping-platoon fixtures the tractor entered after one to four of twelve cars in 18.35–18.85 s. Previously all twelve passed before the tractor entered at 68.1–90.55 s.
- On the same 402-node simulation, applying the traffic checks from `8b56f4a` and the indexing and heading changes from `cf088c0` preserved the 60 s state hashes at all three populations. These were `6b401ee7b1aba5a4`, `e5fd27e7a1175980` and `68d433fee7f3ad51`. On the 404-node build the lane heading table adds 1.60 MiB of vector data. The packed movement table passed 5,495 unique connector endpoint tests and 10,848 heading and projection comparisons. The Sprint 2 control passed 3,529 connector checks and 6,304 geometry queries. Both graphs passed 2,000 route parity queries apiece.
- The 404-node, 1,356-lane graph at `cf088c0` begins with 1,246 parked drivers. Independent 60 s repetitions with the original matrix commands yielded identical checksums of `e7dd9caa34f10b71`, `47961436ceca692b` and `b5f07acf66a80178` at 3k, 5k and 10k. Each held the exact ambient request on 1,200 of 1,200 ticks. These checks preceded the unequal-taper change. The matrix now also rejects any complete ten-minute block with zero finished journeys and exposes block-level discharge through Narrows and express, with stopped-over-120 s counts.

### 404-node follow-up at eb416f1

The preceding one-hour values are preserved as a matched engineering baseline. The following shorter checks isolate the effects of later changes. They cannot stand in for a new matched one-hour sweep or sustained Windows validation.

```powershell
dotnet $bench --breakwater --priority-checks
dotnet $bench --breakwater --breakwater-freeways
dotnet $bench --breakwater --matrix-checks
dotnet $bench --breakwater --active-matrix 5000 --seconds 2400 --drain-seconds 120 --traffic-seed 197
dotnet $bench --breakwater --active-matrix 10000 --seconds 960 --drain-seconds 120 --traffic-seed 197 --trace-lanes "1023,1025,1026,1028,925,1030,927,1032,888,1034,1036,860,904,1331,935,1060,1062,407"
```

The 5k follow-up held exactly 5,000 ambient drivers for all 48,000 ticks plus 0/628/935 scheduled (min/median/max). It completed 8,589 journeys, 1,589 Narrows departures and 141 express departures. The four consecutive ten-minute windows completed 3,358, 1,920, 1,662 and 1,649 journeys. The traffic step p95 was 6.32 ms, reported rate 12.73x and checksum `144c2372e37d301d`. At the cutoff, 493 of 5,823 active drivers had been below 0.25 m/s for over 120 s. After removing new demand for 120 s, 244 of 5,505 met that condition. The worst observed holds at cutoff were 759.9 s at Crown 69→66 and 586.2 s at the cloverleaf distributor 1317→908. The last recorded reason at Crown was a red signal. The snapshot alone cannot establish that the signal was red for that entire wait.

The 10k follow-up used an instrumented copy of `eb416f1`. The lane census is now available through `--trace-lanes` in `1a67e59`. The command includes extra probes for the approaches found in the original run’s global wait list. Each cell is the number of drivers crossing **out of** a lane onto its next connector in the preceding 120 s. The trace also prints queued/total occupancy for each lane including both connecting tapers. Adjacent traces overlap, so these local counts must never be summed as a population. The sample excludes the 120 s demand release.

| End s | 1023 | 1025 | 1026 | 1028 | 1030 | 1032 | Exit 8 off 888 | C direct 904 | Distributor 1331 |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 120 | 30 | 40 | 4 | 36 | 42 | 41 | 10 | 20 | 26 |
| 240 | 24 | 25 | 1 | 10 | 4 | 13 | 7 | 11 | 9 |
| 360 | 22 | 4 | 1 | 1 | 6 | 8 | 7 | 0 | 3 |
| 480 | 11 | 0 | 1 | 3 | 8 | 11 | 10 | 2 | 3 |
| 600 | 7 | 1 | 1 | 2 | 3 | 9 | 5 | 3 | 6 |
| 720 | 16 | 2 | 1 | 4 | 5 | 15 | 9 | 1 | 5 |
| 840 | 13 | 1 | 1 | 2 | 8 | 11 | 9 | 3 | 2 |
| 960 | 16 | 0 | 1 | 5 | 8 | 21 | 10 | 0 | 3 |

All 19,200 measured ticks had exactly 10,000 ambient drivers. Additional scheduled drivers ranged from 0 to 484 with a median of 255. This run finished 6,548 trips, 1,134 Narrows departures and 124 express departures. Of 496 parking departures, none finished parking at another facility within the 960 s test. A 120 s release reduced the active count from 10,484 to 10,068 and left 428 held longer than 120 s. Step p95 was 11.60 ms, the step rate was 6.49x and the checksum was `475097de097026cd`. The longest hold, 963.2 s, began during warmup.

**Discharge and unresolved risk.** Lane 1026 competes with 1025 for 1028. The combined stream then merges successively with 925 and 927 before reaching 1032 at Exit 8. At 10k the short 1026 approach discharged only one driver per two minutes after the first interval. At least one driver took Exit 8 off-ramp 888 in every window. The adjacent 1025 approach and C direct 904 each had two empty discharge windows. Both recovered after the first empty window. Neither had recovered by the end of its second empty window when observation stopped.

The stop clock records movement below 0.25 m/s. At N direct, driver 11826 accumulated 747.4 s below that threshold while advancing on the 935→1062 merge from 77.2 m at 360 s to 102.3 m at 960 s. That establishes extremely slow flow. A permanent mutual blockage was not demonstrated. At Produce 407, semi 3486 stayed at the stop line through the last sample with changing arterial blockers. Its intended movement changed between a left and a right. This remains a possible case of starvation. Keep the priority gap rule and investigate alternate freight access, usable receiving lanes and conflict timing before claiming long-term stability. The next full-duration run should trace the approaches above and continue the release until individual queues either clear or expose a reproducible wait cycle.
