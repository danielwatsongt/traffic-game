# Breakwater • active traffic engineering runs

17 December 2026 · Sprint 3.75 · #94 #103 #110 #111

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
| 5000 | 1800 | 5000 | 442 | 653 / 48 | 7555 | 2068 |
| 10000 | 600 | 10000 | 187 | 187 / 0 | 5439 | 4051 |

Partial readings only. The remaining one-hour tests are in progress.

| Target | Ticks at ambient target | Scheduled min / median / max | Step p50 / p95 / p99 ms | Rate | Longest stop s | Exits Narrows / express | After 180 s, active / stopped >120 s | Hash |
|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 3000 | 72000/72000 | 0/206/387 | 1.92/2.37/3.22 | 25.32x | 1598.8 | 1552 / 148 | 2654 / 54 | `bfdac66ee14ee261` |

**Flow review.** Longest stop is measured in the traffic model, not time lost by a player. The lines below are examples of non-following holds remaining at the peak cutoff before demand release. These deserve a separate investigation even when throughput and population checks pass.

```text
**3000**  waiting 1254.3s 10698 Ash 47->-1 Physical obstacle blocker -1  waiting 1236.6s 10766 Ash 47->-1 Physical obstacle blocker -1  waiting 508.9s 291 Market 45->47 Downstream occupied blocker 10767  waiting 355.4s 9872 C clover loop -1/1 317 898->1317 Following through taper blocker -1  waiting 137.3s 7568 Cloverleaf distributor 1319->1321 Yielding at congested merge blocker 7524
```
