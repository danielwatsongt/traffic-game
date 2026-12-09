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
- #39 is next. Connect reported costs to legal player route search and candidate ranking while preserving the chosen preference and active path across traffic refreshes. The legacy ETA still prorates the current lane cost. #40 can populate the offer provenance line when it introduces offers.
