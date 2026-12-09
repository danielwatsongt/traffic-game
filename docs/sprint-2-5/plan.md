# Sprint 2.5 — Recalculating…

Epic #35. Approved on 2026-12-09. Base 31593f552a6ec2bfab3c5d43fc58898f0a6ab755 (Sprint 2 merge #33).

## Contracts

Traffic supplies read-only observations of speeds, queues and signal delay. The default provider reports observations unchanged. GPS ETA, congestion colors and offer ranking use the same reported sample. Diagnostics compare actual-model and reported ETA for the same route and show sample age and offer provenance. Preserve existing physical traffic, geometry, handling, diagnostic and reproduction workflows. Replace GPS bias and lag controls with reporting diagnostics. The reporting provider can be substituted without changing physical traffic or legal connectivity.

Player route search uses legal lane movements and feasible lane changes from the matched pose. Preserve NPC routing. Backroads, Arterial and Freeway are genuine route preferences and preference costs are used only for route selection. ETA and advertised savings are predicted travel seconds, including partial lane travel and traffic delays. Explicit selection and the active route persist until the player switches preferences, accepts an alternative, or the route becomes infeasible. On infeasibility, automatically recover and retain the selected preference where feasible. Traffic updates can offer an alternative while retaining the active route. Revalidate alternatives from the latest pose and costs on acceptance.

Publish path, progress, remaining distance, ETA, guidance and offer state consistently. Clear stale state on restart, recovery, teleport and loss of a reliable match. Bound traffic sampling and route searches. Refresh promptly for explicit choices and required recovery.

## Approved sequence

| Ticket | Change | Focused gate |
| --- | --- | --- |
| #41 | Observation/reporting boundary, honest provider and diagnostics | Identity behavior and fake-provider isolation with deterministic traffic |
| #39 | Legal player route search, traffic-aware ETA and stable choices | Legal transitions and positioning, traffic cost fixtures, preference persistence and search cadence |
| #38 | Legal maneuvers, route distance and automatic missed-turn recovery | Ramps, merges, forks, off-road recovery, restart and debugger junction hopping |
| #36 | Larger unified HUD with persistent scale, distance, ETA, guidance and selection | Default 25–30% width, responsive layout, no diagnostic overlap or driving-input conflicts |
| #37 | Simplified class-based map, grade separation, active route, reported congestion and zoom/orientation modes | Legibility at zoom levels and at interchanges, all routes, M full-city view and screenshot capture |
| #40 | Opt-in faster offers with description, paired ETAs, savings, controls and lifecycle | Accept revalidates, decline preserves route, expiry and dedupe work, timely divergence, continuous driving |
| #42 | Regression coverage, tuning notes and playable Windows build | Edit/Play suites, existing headless and layout checks, smoke and performance checks |

Use a fresh dedicated subagent for each ticket in sequence. Each must inspect the current implementation, validate and commit on this branch with the ticket reference. Review and resolve each handoff before starting the next. Record commits, validation, outstanding issues and the next task here. Update issue progress. After #42, use a fresh integration agent to check the combined changes against the tickets and plan.

Smoke all three preferences, Medium and Heavy traffic, restart/recovery, F2–F6 and junction hopping, screenshot capture, and HUD at 2564 × 990 and smaller sizes. Record search timing and frequency. Favor playable QA over long autonomous benchmarks. Hand off the first smoke-tested Windows executable while other validation runs, keep its directory intact and use separate paths for later builds. Deliver one ready-for-review PR with Closes #35 and closing references for #36–42. Merge only after human QA and explicit approval.

## Progress

- Created the epic worktree at the approved base.
- #41 complete in the reporting boundary commit. The default provider returns the current read-only observation. Navigation samples on first update and at most once per 40 traffic ticks thereafter. GPS ETA and the standard map use the reported sample. The debugger shows both ETAs for the same path, report source and age, and a placeholder for offer provenance.
- #41 validation passed the 34 Unity Edit Mode simulation tests, the TrafficBench Release build, both generated-city and regional world checks, and the regional layout audit. A delayed test report reversed a candidate ranking with identical driver state.
- #39 complete in `Use legal lane routing and traffic-aware ETA (#39)`. The player planner searches lane entries, using baked legal connectors and adjacent changes with enough parallel pavement and clearance. The same reported-time model ranks candidates and prices the active path. Road-class weights apply only to preference searches. A cost refresh updates the active ETA and inactive choices while preserving the feasible active itinerary. A missed movement triggers a search with the selected preference.
- #39 validation passed all 39 Unity Edit Mode tests, the TrafficBench Release build, the generated and regional world checks, and the regional layout audit with zero low-clearance crossings. All six steady/obstruction traffic hashes matched #41 at 100, 500 and 1,000 vehicles. A Release diagnostic run at the actual regional spawn measured about 13 ms for the initial three searches, including warmup, and about 2 ms per subsequent fastest-route query. Traffic samples and routine inactive-choice searches are bounded to once per 40 traffic ticks (2 simulation seconds). Repeated recovery attempts are spaced by at least 10 ticks. Explicit preference switches search immediately.
- #38 is next. `Navigation.ActiveRoute` describes the current lane station or remaining connector and the remaining legs. Each leg exposes its entry lane, ordered lane changes, and departure lane. The next connector is from that departure lane to the next leg's entry. Follow `Match` with `Update`, and call `InvalidateMatch` before an explicit reposition to clear stale route state while retaining the preference and samples. Route distance, maneuver presentation and gameplay recovery integration belong to #38.
- #40 can call `FindFastestRoute` at its offer cadence. After matching and updating the latest pose, use `RevalidateRoute` to get a currently feasible candidate, compare both plans with `EstimateRouteSeconds` on the same `ReportedTraffic` sample, and call `TryActivateAlternative` on acceptance. A successful activation retains the selected preference for recovery. Compare road itineraries for offer identity because route snapshots also carry current progress. Offer thresholds, expiry, provenance and acceptance UI belong to #40.
- The ETA uses cycle-average approach delay and a two-second queue headway. The model works from sampled lane pace and counts overlapping stopped-car delay once. Provider cost adjustments apply to the traveled fraction of their lane. Lane-change feasibility uses geometry and road speeds, with live gap selection left to driving. Preferences can converge on shared corridors. The Windows drive validator consumes planned connectors and lane changes. A live Windows playthrough remains part of the later integration gate.
