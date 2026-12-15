# Sprint 3.4 · The Infrastructure Bill · execution record

## 2026-12-15 · Phase 1 · awaiting owner review

Traffic-game, detached origin/main at 5964755, planning worktree sprint-3.4. Lead session 01a27afd-05dd-7490-b04b-35ee6e518898. Retrieved #83 and #69, #70, #71, #72, #73, #64, #85, #86 and #77 including comment threads. No comments returned. No implementation approval. Read-only terrain and rail reviews completed. A temporary .NET survey outside the worktree baked the unmodified regional layout for seed 197 and sampled the three TrafficBench world-only choices. 238 nodes, 307 street records, 782 lanes. No gameplay edits, commits, PR, Unity runs or build handoff.

### Review package

[Plan](plan.md) and [comparison](compare.html) with matching PNG maps. GitHub formal sub-issue and blocked-by lists returned no entries for the ten issues. The epic body and ticket text establish the nine children and ordering. Read-only reviewers covered terrain, collision, clock, crossing claims and GPS. Surveyed centerline intersections and sampled elevations. The two polylines intersect three freight and five light road sites at proposed grade, with grade separation at the D3 road, A and B for freight and B for light rail. Zero-traffic GPS lane sums 6.524 / 5.689 / 7.309 km for arterial / freeway / backroads. Headless Chrome verified the correct image and overlay for all eight map/route combinations and enlargement. Visually reviewed both maps and the backroads overlay.

No implementation branch, pending changes outside docs in this worktree, ticket writes, automated gameplay regression, performance trial or human QA. Temporary planning survey and browser checks are outside the worktree at C:/unity/traffic-game/survey83. Exact clearance, train timing, physical driving and the historical maximum-stop outlier remain open. Next step after explicit map and plan approval is G0. Preserve these uncommitted documents when creating the feature branch. Merge remains separately gated.

### Runtime checkpoint

Read-only local session metadata and cumulative token_count fields, 2026-12-15 UTC. All sessions gpt-6.3-astra, high effort, CLI 0.177.4. No model or effort change observed. Persistent mode unavailable. Cached input and reasoning are subsets. Use only the lead row for the session subtotal, without adding parallel times or worker counters. Excludes final record update and reply.

| Role and session | UTC start → snapshot | Elapsed s | Input | Cached | Output | Reasoning | Total tokens |
|---|---|---:|---:|---:|---:|---:|---:|
| Lead 01a27afd-05dd-7490-b04b-35ee6e518898 | 18:36:43 → 18:51:55 | 912 | 2148294 | 2080573 | 18581 | 1303 | 2166875 |
| Rail 01a27b03-39ce-7211-bf46-bc2984d9e430 | 18:42:18 → 18:43:09 | 50.3 | 381308 | 352030 | 1205 | 17 | 382513 |
| Terrain 01a27b03-4756-7c23-ba8d-787c27c91c08 | 18:42:22 → 18:43:24 | 62.1 | 532277 | 495757 | 1725 | 124 | 534002 |

Account snapshot at the lead checkpoint reported weekly 0.0% used, reset 2026-12-22 18:34:45 UTC. Five-hour usage and reset unavailable. These are account limits independent of session token totals.

## 2026-12-15 · G0 · approved

Owner approved alignments and G0–G5, amending light rail to single track with passing loop, deterministic block control, service tuning and debug dispatch. Branch epic/83-infrastructure-bill from unchanged 5964755. Same lead session as Phase 1. No merge authorization. Workers own rail service, traffic integration and street works respectively. Lead owns common layout, integration, Unity serialization and release. Baseline archived from main separately. World-only, layout audit and regional movements passed. 238/238 nodes reachable and returning, 65.22 km of surface and 24.37 km of freeway. Historical stop reproduced by traffic worker in control, investigating lanes with no legal onward movement.

### G1–G2 · first integration

63864c9 binds routes, 72b4742 dispatch, 3d80f05 road safety and ETA, 3bba8e3 pressure fixtures, 83635f3 rail player integration, 3040e9d street treatments. Main was unchanged. The loop platform moved to Z −1050 for a straight tangent. F10 controls use safe requests and explicit visits. Regional seeds 197/311/11/9999 retained connectivity. Initial EditMode 89/89. Preflight pressure 3,000 NPCs for 900 s, five simultaneous closures, zero road/train conflicts, no pending tracked queues at end. Service checks and isolated exit/queue checks passed across 28 lanes. Early build in progress. GPS worker is preparing matching and reentry, street worker adding audit, traffic worker investigating unreachable lane choices. Independent reviews and full validation pending.

Fresh main Release zero-intensity Freeway probe 1,800 s at 1k/3k/5k gave 3,020/5,825/7,261 journeys and 0.655/3.058/3.355 ms p95. Sprint 3 Windows control disabled at 3k gave 6,127 journeys, 801 stopped, max stop 1,783.7 s, no unsupported, elevation, proxy or visible removal errors. Logs/base*.txt and Logs/baseline3000.log.

### G2 handoff and G3 review

Early owner handoff delivered at 11:14 local. Preserved Builds/Sprint34-Early/BeThereInFive.exe. The early player predates GPS and physical NPC maneuvering. Early rail fixture entered all eight sites, drove on each deck and hit both naturally scheduled services, then recovered. The first extended Windows check found fascia interference at the stack and one inherited 0.84 m lane 577 shoulder overlap. Limited solid undersides to the treated spans and tapered the spare inner shoulder of the B south → A southwest ramp. No movement or lane alignment edits. The new ramp audit passed 714 freeway and 417 ramp samples.

Independent reviews found skew gate/queued car overlaps, terminal tram slot swapping, parapet end gaps, stale rail queue costs after crossing, a platform access ambiguity and slow reversal drift. Corrected in 266133a, 4082ab6 and cbe38ec. Candidate Windows rerun passed 13,052 bridge edge rays, 28 lowered-arm and hull checks, 8 reversing car bodies, L4/H3 GPS targets with ETA, both natural train impacts, and 54,375 street samples. Street and rail physics in Logs/checkrail2.log, stack check in Logs/ramp5000.log. The fitted survey found zero differences across all 307 original road polylines. Checked all 12 comparison views plus enlargement in Chrome.

### G4 · in progress

Owner added physical NPC recovery after ramming on #83. Assigned separate worker to TrafficBridge and maneuver tests. Allow a boxed-in NPC to remain displaced, with no timeout snap. The ordinary player Backspace function remains separate. Historical stop changes in db1e5f6. 30-minute Windows audit at 3,000 NPCs ended at 6,198 journeys, 654 stopped, 87.3 s maximum current wait and no trajectory audit errors. Held-out high-density soak and paired controls in progress. Next checks include separate incident fixture, all integrated Unity tests, rendered and scripted player trials and fresh review build. No merge approval.

### G4 ? owner addition and regression

2590161 adds the physical incident maneuver and fixture. The initial fixture left a stopped driver unable to move. Explicit wake and rolling contact, a properly parked fixture player, checks for a second hit, and same-side clearance for static rejoin exclusions fixed the test. The current audit exercises a real impact, a controlled obstructed pose, both gears and an aligned handoff. No forced repositioning for real displaced NPCs. Review executable repeated the result in Logs/finalimpact.log. Four initial PlayMode tests logged an invalid BoxCast direction. Normalized the query and checked nearest shared pavement in 32cb7b4. Windows rail4.log then passed both H3 passing directions, bridge access, estimated legal reentry and all physics checks. EditMode passed 101/101. Full PlayMode rerun in progress.

Windows Review released locally at Builds/Sprint34-Review/BeThereInFive.exe and verified identical across all 183 files to the tested RoadCheck build. Early remains intact. [Guide](review.md) and [full measured evidence](evidence.md). All 18 disabled route trials passed, both service replays matched and the two-hour 5k stress run drained its tracked crossing queues. Director regression passed all 15 matrix runs, 12 individual powers, parity and replay. All nine tickets updated. No implementation of Epic #84.

### G5 · review release · 2026-12-15

Final integrated code 32cb7b4. Unity Editor processes returned zero. 101/101 EditMode and 24/24 PlayMode passed. Release handoff at Builds/Sprint34-Review/BeThereInFive.exe, independent integration review complete. See [evidence](evidence.md) for the final paired timings, failed intermediate runs, reruns and owner checks. At 1k the scripted arterial became boxed in after a collision. Held-out arterial arrived. Backroads arrived late when allowed more time. No deadlock among the tracked rail cohorts. Final approval gate remains owner QA and explicit merge authorization.

#### Cumulative session checkpoint

Same project and model throughout. Session metadata and latest cumulative token_count entries from local Codex session logs, UTC. All gpt-6.3-astra high, CLI 0.177.4. Persistent mode unavailable. Supersedes all prior snapshots, including the first turn. The lead row alone is the conservative non-overlapping epic subtotal, including the approval interval in elapsed time. Cumulative worker context may overlap. Never sum worker rows, cached tokens or reasoning subsets into that subtotal. Account snapshot at this checkpoint reported weekly 6% used, reset 2026-12-22 18:34:45 UTC. Five-hour snapshot and reset unavailable. Excludes final report, PR creation and response.

| Role | ID | UTC start – checkpoint | Elapsed s | Input | Cached subset | Output | Reasoning subset | Total tokens |
|---|---|---|---:|---:|---:|---:|---:|---:|
| Lead | 01a27afd-05dd-7490-b04b-35ee6e518898 | 18:36:43 - 19:51:45 | 4503 | 77660251 | 77292573 | 90408 | 11078 | 77750659 |
| Planning rail | 01a27b03-39ce-7211-bf46-bc2984d9e430 | 18:42:18 - 18:43:09 | 50 | 381308 | 352030 | 1205 | 17 | 382513 |
| Planning terrain | 01a27b03-4756-7c23-ba8d-787c27c91c08 | 18:42:22 - 18:43:24 | 62 | 532277 | 495757 | 1725 | 124 | 534002 |
| Rail service | 01a27b15-17bc-7511-9d72-5f068ac16c01 | 19:01:49 - 19:12:41 | 652 | 2978025 | 2931513 | 10690 | 2141 | 2988715 |
| Traffic and ETA | 01a27b15-2e67-7413-8d7b-730cc3ebaebf | 19:01:55 - 19:21:21 | 1166 | 9803816 | 9692169 | 20324 | 4619 | 9824140 |
| Streets | 01a27b15-4285-74c2-b501-6a6f900a0c7c | 19:02:00 - 19:16:40 | 880 | 8513595 | 8420888 | 17904 | 3253 | 8531499 |
| GPS | 01a27b1f-2429-7a62-bc1a-146d88eaf04e | 19:12:48 - 19:17:57 | 309 | 5459263 | 5404338 | 11528 | 1183 | 5470791 |
| Dispatch review | 01a27b22-30ab-7b02-bd2e-6c22f1ba1487 | 19:16:08 - 19:18:29 | 141 | 3303940 | 3250508 | 3928 | 1868 | 3307868 |
| Physics review | 01a27b22-c78a-7041-88e1-56fe437da747 | 19:16:46 - 19:21:54 | 307 | 7746498 | 7681705 | 7509 | 1368 | 7754007 |
| GPS review | 01a27b24-bfd0-74d3-ab39-479fff185aea | 19:18:55 - 19:22:31 | 216 | 4518210 | 4474045 | 4241 | 919 | 4522451 |
| Stack | 01a27b27-ac89-74c0-bb4c-b5838aaf69a2 | 19:22:07 - 19:24:00 | 113 | 3175513 | 3136956 | 3598 | 609 | 3179111 |
| NPC maneuver | 01a27b28-4d77-7813-9c4c-f62cbafe0b1c | 19:22:48 - 19:34:09 | 681 | 10255527 | 10202834 | 11280 | 1472 | 10266807 |
| NPC review | 01a27b2f-8cb5-7891-8acc-f289a68e4b08 | 19:30:43 - 19:31:41 | 58 | 2687476 | 2660114 | 1194 | 256 | 2688670 |
| Integration review | 01a27b3c-e5ce-7701-b328-4f7e953b4b3a | 19:45:18 - 19:46:07 | 50 | 2879806 | 2844148 | 1044 | 268 | 2880850 |

## 2026-12-15 · Owner QA follow-up on PR #88

Same epic branch, lead session and model. QA remains open. From b7aa0f6, 9cfebca addresses #77 forward reroutes and South Valley reversals. 136c460 addresses the bent arterial at J9 with split phases and a reproducible TrafficBench measurement. The first Windows parking audit moved both parked bodies (2.23 and 1.48 m), stopped an NPC for 91 ticks and passed reset. Road 195 diagnosis on the review build found 324.54 m of unpriced intermediate connectors. D1, cloverleaf, rock material and guardrail integration, regression testing and an updated review build are in progress. No merge approval.
