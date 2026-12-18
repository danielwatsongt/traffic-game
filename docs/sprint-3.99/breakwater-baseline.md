# Breakwater before the density and connectivity experiment

Use the Git tag `breakwater-sprint-3.99` and the QA16 Windows build for comparisons. The last gameplay commit is `9a7b737154e162d4cefd8b159ea03eae41f49be5`. The tag identifies the merge on main. No density or connectivity experiment is included.

## World seed 197

| Measure | Reference |
| --- | ---: |
| Land area and land uses | 12 by 10 km, 6 land uses |
| Surface roads and freeways | 209.3 km and 55.3 km |
| Street records | 639 |
| Junctions shown by the player | 319 |
| Graph nodes reachable from home and back | 425 of 425 each way |
| Lanes and total lane length | 1,412 and 699.1 km |
| Unique connectors | 5,655 |
| Directed home to job pairs checked | 858 |
| Rail lines and road crossings | 3 and 9 |
| Parking facilities and bays, excluding the workplace | 324 and 6,718 |
| Pedestrian, deer and herd crossing sites | 69, 31 and 2 |
| Arterial, freeway and backroads initial estimates | 525, 564 and 698 seconds |

The .NET 8 TrafficBench manifest is `a39f5419f8a65acc` (v2, 1,082 tiles). The Unity 6000.6.12f1 Windows player reports `ba4e1717391b003e`. Compare each runtime against its own recorded value. These identifiers differ on the same source revision.

## Traffic seed 197

Use 5,000 ambient vehicles with normal scheduled parking, mixed fleet and Director off. After a 600-tick warm-up, measure 600 seconds at 20 Hz. Two .NET 8 runs produced the same hash, `0320aaa7cd6484e9`.

| Measure | Reference |
| --- | ---: |
| Ticks at ambient target | 12,000 of 12,000 |
| Active vehicles including scheduled trips, min / median / max | 5,000 / 5,174 / 5,365 |
| Mean moving / queued below 0.25 m/s | 4,479.0 / 697.9 |
| Completed journeys during measurement | 3,999 |
| Longest stop | 259.6 seconds |
| Invalid states / route repairs | 0 / 1,352 |
| Narrows exits / express exits | 601 / 44 |

These figures describe one demand pattern. They do not establish average travel times for all seeds. Keep fixture parameters fixed when comparing layouts. Use the final sprint results here instead of the intermediate timing experiments in the [QA log](../sprint-3.99-qa.md).

## Reproduce

From the repository root in a checkout of the tag, use the .NET 8 SDK (tested with 8.0.300). Export the map independently for each revision. The JSON contains sampled road and rail coordinates, parking, crossings and routes. The tagged source retains full geometry.

```powershell
New-Item -ItemType Directory -Force Logs | Out-Null
dotnet build Tools/TrafficBench -c Release
$bench = 'Tools/TrafficBench/bin/Release/net8.0/TrafficBench.dll'
dotnet $bench --breakwater --seed 197 --breakwater-world --export-atlas Logs/breakwater-197.json
dotnet $bench --breakwater --seed 197 --matrix-checks
dotnet $bench --breakwater --seed 197 --traffic-seed 197 --active-matrix 5000 --seconds 600 --replay
```

QA16 atlas SHA-256 was `f1a35549dd67e30b1d607e3abb85c704cdbffb3a0688d45bbb45127363fb6198`. After changing the map, compare reachability, trip alternatives, queues and completion counts alongside the changed geography. A changed simulation hash is expected when the layout changes.
