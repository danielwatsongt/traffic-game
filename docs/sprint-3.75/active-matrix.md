# Breakwater • active traffic engineering runs

17 December 2026 · Sprint 3.75 · #94 #103 #110 #111

## Scope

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
    dotnet $bench --breakwater --active-matrix 10000 5000 3000 --traffic-seed $seed --seconds 600 --drain-seconds 60
}
```

Add `--replay` for a second run and hash comparison in the same process. Use a pinned simulation revision when comparing hashes. Limits and density checks apply to the measured interval. The optional drain stage prints the active remainder and counts of long-stopped vehicles. Its numbers are diagnostic. Use `--endurance 3000 5000 10000 --endurance-seconds 3600` for the separate full ordinary-car physical continuity suite and `--freight-checks` for articulated traffic. The 1k, 400 and other small fixtures only reproduce isolated behavior.
