# Sprint 3.4 · Owner QA follow-up

These results extend the original [evidence](evidence.md) on [PR #88](https://github.com/danielwatsongt/traffic-game/pull/88). Review baseline b7aa0f6, revised simulation 6449f30, neighborhood build 893373a. Both simulations used world 197, natural rail service, no Director, no player obstruction, corridor demand 0.78 and fixed observers. The screenshots provided the reference location, tick and density. They do not record the player's input history.

## East Ravine · junction 9

The bent arterial used to lose its through lanes at the bend, with competing movements on green. All three lanes now continue by position, with protected time for each arm and 1.6 seconds of all-red between them. Traffic demand and Director shifts latch at cycle boundaries. Local GPS observations use the actual split. The simpler NPC trip planner retains its citywide 9 second signal estimate.

At tick 7,011 the fixed observer saw **89 → 34** stopped vehicles. Over 600 seconds at 3,000 vehicles, all four approaches discharged more cars. Total passages rose **199 → 304** and cumulative stopped time fell **44,553 → 24,886 vehicle-seconds**. Queues still form, particularly on the single-lane approaches.

| Incoming road | Crossings before → after | 95th percentile wait among cars served, seconds |
|---|---:|---:|
| 11 | 19 → 51 | 365.8 → 208.2 |
| 12 | 32 → 51 | 207.4 → 149.7 |
| 19 | 89 → 114 | 276.5 → 108.9 |
| 20 | 59 → 88 | 240.2 → 105.9 |

With the standard 600-tick fill, 30-minute runs at 3,000 cars improved from 585 to 850 passages on seed 197 and 553 to 831 on seed 311. Mean stopped counts fell from 89.2 to 39.5 and 100.5 to 27.6. At 5,000 vehicles, 519 passed in 15 minutes, with 70.4 stopped on average. No illegal exits or overlapping vehicle rectangles were detected in the measured junction in these runs. Queues can move downstream. Mean stopped at J25 rose from 90.7 to 108.8 on seed 197 and fell from 104.6 to 90.4 on seed 311.

## D1 and Cloverleaf A

The old NPC search skipped 324.54 m of connectors on the northeast distributor. Its nine segments cost 28.64 seconds against 31.23 on the mainline. Including the missing internal pavement alone takes the distributor to 48.92 seconds. NPC search now includes missing distance using each carriageway's node span. The player GPS already priced connectors. Genuine transfers and congestion-driven detours remain possible.

Two short D1 links now retain three lanes, including the reported 5.3 m pinch on road 170. Four distributor links now retain two. The six outside lanes are appended after the previous 782 IDs. All 307 streets remain. These short widened segments move the pavement center outward while preserving the original through lanes. A blocked diverging leader still protects its shared entry until the paths have separated.

15 minutes per traffic seed at 3,000 cars. Planned returns count drivers entering the distributor from A whose next non-distributor road is also A. The loop column measures roads 195–198 below 1 m/s, including arrivals from the crossing freeway.

| Seed | Stayed on A | Planned returns | Loop vehicle-seconds | Whole distributor vehicle-seconds |
|---|---:|---:|---:|---:|
| 197 | 271 → 411 | 160 → 3 | 347.1 → 3.2 | 844.8 → 1,472.0 |
| 311 | 315 → 426 | 122 → 13 | 372.3 → 2.7 | 1,894.9 → 1,830.1 |

The loop merge shown in the screenshot cleared much faster. The separate downstream outer-ramp merge still queues and worsened on seed 197. Neither seed ended with vehicles below 1 m/s anywhere on this distributor. No trip deletion or demand reduction was introduced.

## Reproduce

Build Tools/TrafficBench in Release. For comparison, compile the same tools with SimulationSource pointing to an export of b7aa0f6 Assets/Simulation. The benchmarks use the same observer, density and initial fill on both versions.

```powershell
dotnet build Tools/TrafficBench -c Release
$dll = "Tools/TrafficBench/bin/Release/net8.0/TrafficBench.dll"
dotnet $dll --sprint-2 --ravine-review --seconds 600 --fill-ticks 278
foreach ($seed in 197,311) {
    dotnet $dll --sprint-2 --ravine-review --traffic-seed $seed --seconds 1800
    dotnet $dll --sprint-2 --clover-review --traffic-seed $seed --seconds 900
}
dotnet $dll --sprint-2 --ravine-review --density 5000 --seconds 900
```

## Streets, farms and navigation

| Mesa Loop before | Mesa Loop after |
|---|---|
| ![Outer sidewalk missing at the bend](mesa-before.png) | ![Continuous sidewalk at the same camera pose](mesa-loop.png) |

Both captures use the same seed, camera pose and zero traffic. Driveway tapers remain mountable. The narrow inner corner at Mesa Gate needed a separate adjustment to keep its grass shoulder under the concrete. The stop sign, lanes and adjoining streets stay in place.

* **Parked vehicles** share cabin and wheel geometry with NPCs and retain red lenses. They are sleeping 1,350 kg bodies. A hit can move one into another and leave it blocking a lane until pushed away or the world restarts. The Windows impact test measured 2.23 m and 1.48 m displacement, an NPC stopped for 91 ticks, and a successful reset. The moving-traffic recovery test also reversed, steered forward and rejoined within 6 cm, with zero sideways step reported. The lenses are decorative.
* **D1 and Creekside** now have a closed rail along the reported exposed deck edge and matte, brown-gray faceted stone at the cut. The street audit includes 266 D1 edge samples and 1,536 vehicle-sized path sweeps. Seed 197 also exercised 54,244 lane samples and 36 neighborhood sidewalk probes. Captures in local Logs include edge3.png, d1lane2.png, rock2.png and QA6j1/j2/j71.png.
* **Farm scenery** uses seeded placement, static collision bodies and batched detail. WestFarm has facing gaps in both fences, graded access on both sides of the raised public road and two stationary herds. East Valley has a second farmyard. Crop rows are visual geometry over driveable ground. The dirt tracks use loose-surface physics. There is no livestock controller, automatic crossing or new Director power.
* **Navigation** ranks onward routes ahead of turnarounds, even with a long wait for a left turn. Offers exclude reversals and are checked again at acceptance. A required legal return remains possible after a genuine missed turn. An automatic change masks both the old and replacement guidance for 1.5 seconds of unscaled time. The map, traffic and position remain live. Tests cover the display at 1.499 and 1.500 seconds, route-line removal and restoration, a preference change and manual acceptance. Initial route selection and routine traffic updates do not impose this delay.

## Validation detail

On the final simulation, both fresh replay and zero-versus-disabled parity matched. All 15 Director matrix scenarios and 12 solo cases passed. The 30-minute infrastructure runs at 1k, 3k and 5k completed 3,710 / 7,122 / 8,897 journeys with zero measured train conflicts. Tracked queues drained after 9.1 / 9.1 / 436.1 seconds when demand stopped. The 5k drain is longer than the 411.1 seconds in the first review. These are pressure measurements, not guarantees of short waits.

The QA6 Windows player ran 300 simulated seconds per observer with the Director off. J1 at 1k, J9 at 3k and the cloverleaf at 5k reported zero unsupported vehicles, elevation errors, proxy errors and visible removals. QA7 repeated the 3k observer at WestFarm J33 with the same zero counts. Windows street and rail audits passed on world seeds 197, 311 and 0, with 16 cows, 2 barns, 2 farmhouses, 4 crop plots, 5 dirt drives, 483 gate surface and obstruction probes, and both train impacts per world. These probes sample the physical surfaces along three parallel lines. Human handling review remains open.

For the 1,800-second freeway run at intensity zero, simulation p95 at 1k / 3k / 5k was 0.718 / 2.626 / 3.996 ms versus 0.766 / 2.226 / 4.265 ms in the initial review. Other validation processes were active during these runs. The 3k result prompted a matched rerun. Timings are simulation ticks, not rendered frames.

The matched rerun used the same benchmark tool, seed 197, Freeway, intensity zero, 600 seconds, alternating builds within each density. At 3k the repeat difference was 2.7%. The larger difference in the long run did not reproduce. The machine was also running validation jobs. Treat small differences as noise.

| Population | b7aa0f6 p95 tick ms | Revised p95 tick ms |
|---|---:|---:|
| 1,000 | 0.817 | 0.721 |
| 3,000 | 2.195 | 2.255 |
| 5,000 | 3.924 | 3.767 |

All 18 disabled 30-minute commute probes passed with zero illegal movements or jumps across two traffic seeds, all three commutes and the three densities. Logs include ravf*, cdf*, cdorig*, qaf-trip*, qa7-trip-*, qa7-perf*, qa-match-*, qaf-infra*, qaf-matrix, qaf-solos, qaf-replay and qaf-parity.

## Windows handoff

QA7 at 226218e passed 111/111 EditMode and 26/26 PlayMode tests with zero skipped. QA8 at runtime commit 7d9372f only adjusts the farm drives, East Valley curb cut and their audit. The final player passed street and rail checks on seeds 0, 197 and 311, including 2,230 drive triangles per seed with no inverted faces. No additional full Unity run after the small driveway follow-up. The final player captures use the game camera and a composited minimap. Human driving, timing feel and merge approval are outstanding.

![WestFarm gate, paired wheel tracks, cows and farmyard](westfarm.png)

To visit the WestFarm gate directly from the project root, launch the player with the existing reproduction tools. Omit the flags for a normal commute.

```powershell
& .\Builds\Sprint34-QA8\BeThereInFive.exe -commute-repro-at 0 -commute-density 0 -commute-teleport "-2483.49,31.9,-14.10,22"
```

Run the Windows checks in [the original evidence](evidence.md) with the QA8 executable. Use -commute-parking-audit for the chain impact, or -commute-rail-check -commute-street-audit with optional -commute-world-seed 311. See Logs/railQA8.log, qa8alt0.log, qa8alt311.log, qa7-EditMode.xml and qa7-PlayMode.xml.
