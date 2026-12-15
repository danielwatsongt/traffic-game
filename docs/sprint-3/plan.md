# Sprint 3 | God Hates You

**Revision 2 • Supervisor and subagent execution • Approved 2026-12-15 with additions below • Epic #52 • main 9f80396**

## Approved additions

- A separate debug-only Ignore Relief switch bypasses gameplay relief including hopeless lateness. It defaults off and resets on restart. Safety, eligibility, lifecycle, global disable and concurrency remain mandatory.
- Clear and Solo is atomic. Discard pending triggers, cancel all existing effects through normal release, isolate the chosen power and retain claims through safe drain.
- At G4 prioritize a playable Windows build containing all core powers. Hand it to the owner before exhaustive G5 validation and preserve it for concurrent human QA.

## Session record

2026-12-15 | traffic-game | main | #52 and #53–61 | 01a27a8b-3acf-79e3-a3f8-678e7800180e
Codex CLI 0.177.4, gpt-6.3-astra, medium effort. Persistent effort setting unavailable. No observed model or effort change.
Verified main against origin HEAD, read AGENTS.md, retrieved all ten open issues plus #8 and #9 and their empty comment threads. GitHub GraphQL shows no further subissues or dependency edges on #52–61. The child relationship is in the issue text. Inspected simulation, Unity loop, GPS, tests and prior validation record. Planning only. No implementation, branch creation, commit, tests, benchmarks or build. Approval pending.

## Baseline and design constraints

- CommuteServices.Director currently rolls periodically, owns one expiry, writes SlowDriver/FastDriver/BoostNode, and couples demand to a pending signal shift. Its force path can bypass disable. Replace that runtime path with one scheduler. Keep the existing seeded legacy fixture as a reference, preserve its assertions and add equivalent coverage for the production path. Never run both paths in a commute.
- CommuteGame.StepSimulation advances Traffic at 0.05 s through bridge.Tick, updates signals and refreshes navigation before Director.Step. Retain that observation boundary. Check arrival before new starts. Stage effects for the next applicable domain update. Drain releases before the next affected step, including while player lane is invalid. No decisions in rendering, IMGUI or physics substeps. Keep testing and existing audit modes isolated by default. Add explicit hostile audit configuration.
- Navigation.ActualEta prices the selected route, which can itself depend on reports. Price a separate legal lookahead from actual observations and physical pose for physical targeting and slack. Cache by pose segment, actual sample and explicit player intent. Reuse PlayerRouting with independent scratch space. A displayed suggestion or report revision cannot change that path. Explicit acceptance or a physical turn can. Show selected-route true and reported ETA side by side, label any separate targeting estimate. Preserve source validation, sampling cadence and display smoothing.
- Preserve traffic tuning, default launch behavior, -commute-director, restart, pause, single-step, time scale, maps, recovery, diagnostics and F2–F8. Keep existing enable, probability tuning, force and recent-event access backed by the new system. No hidden second roll.

## Supervisor and subagent execution plan

The lead engineer supervises delivery. This division of work applies to development only. The game retains one deterministic Director. No implementation agents start before owner approval.

The lead owns architecture, sequencing, shared interfaces, integration, code review, final validation and release decisions. Use at most three concurrent subagents alongside the lead. Assign a fresh, narrowly scoped task for each independent deliverable. Keep design decisions, contract versions, task status, evidence and unresolved risks in this record. Workers return concise summaries and focused diffs. The lead inspects the actual changes and investigates failures directly.

### Integration checkpoints

| Gate | Dependencies and parallel work | Lead acceptance before advancing |
| --- | --- | --- |
| G0 — Baseline | After approval verify main, create one clean worktree on epic/52-god-hates-you and carry this record into it. | Record approved revision, baseline commit, regression hashes, suites and performance fixtures. Separate existing failures from new failures. |
| G1 — Contracts | Lead establishes #53 registry, scheduler, effect ownership, deterministic clock and randomness, #54 observation interfaces and #60 event and command formats. An independent architecture reviewer examines the proposed contracts before they are frozen. | Resolve findings and prove registration, rollback, expiry, zero intensity and deterministic arbitration with a synthetic power. Publish the contract revision, test fixtures and file assignments before dispatching dependent work. |
| G2 — Observations and tooling | After G1 run #54 sensing, #60 debug presentation and #61 benchmark fixture work in parallel against synthetic inputs. | Integrate truthful sensing first, then connect the debug panel and benchmark harness. Verify provider isolation, stable opportunity IDs, generated controls and baseline parity. Freeze concrete domain adapter contracts. |
| G3 — First powers | After G2 run #55 demand, #56 behavior and #58 reporting in parallel behind distinct adapters. | Integrate one at a time in issue order. Verify each in Solo, then combined. Check budget contention, recycled targets, truthful physical targeting and equal-input replay. Independent correctness review on the integrated revision. |
| G4 — Road events | After G3 stabilize occupancy, route and driver hooks. Run #57 signals and #59 temporary events in parallel. A third worker can finish #60 presentation tests against the frozen event format. | Integrate signals before restrictions. Verify coordinated signals, stalled traffic, queues, recovery, clearance and simultaneous notifications. Repeat correctness review for the new interactions. |
| G5 — Release | After G4 finish #60 replay and the #61 matrix. An independent regression reviewer compares the candidate, baseline and evidence. | Lead verifies fixes, repeats affected gates, runs final suites and Windows checks, reconciles all nine acceptance records and reports remaining human QA. |

These are internal engineering gates. After plan approval continue through them automatically except for escalation conditions in AGENTS.md. If a contract changes, pause only affected assignments, revise the contract and fixtures centrally, then reissue those tasks. A failed gate blocks dependent integration until resolved.

### Worker briefs and acceptance

Each assignment includes its issue, base revision, allowed paths, read-only dependencies, explicit exclusions, test cases and expected evidence. The following are proposed ownership boundaries. The lead records exact file names before dispatch, including test files and Unity metadata. Each worker owns only its listed module and dedicated tests. The domain acceptance table below remains binding.

| Worker | Exclusive scope | Required handoff evidence |
| --- | --- | --- |
| #54 sensing | New Director observation and opportunity files | Seeded lane changes, connector jitter, missed routes, relief and actual-only lookahead. No extra rolls for a lingering opportunity. |
| #60 presentation | New God panel, feed and toast files plus dedicated UI tests | Synthetic power appears automatically. Solo, manual triggers, override resets, event ordering and input focus pass. No game-loop edits. |
| #61 fixtures | New TrafficBench Director scenarios and comparison helpers | Reproducible fixture IDs, paired seeds, bounded summaries and detectable deliberate divergence. Lead runs benchmarks. |
| #55 demand | Demand power and route weighting policy | Legal origins, saturation rejection, population cap and release. No direct spawn or movement writes. |
| #56 behavior | Driver powers and modifier calculations | Safe bounds, legal gap and merge decisions, old/new lane interaction, expiry and trip identity reuse. |
| #58 GPS | Reporting decorator, deceptive offer policy and dedicated fixtures | Bounded same-source reports, legal offers, preserved preferences and equal physical traces under matched accounting. |
| #57 signals | Signal power and timing proposal calculations | Phase boundary sweeps, wait caps, cancellation and clearance evidence on ordinary and coordinated junctions. |
| #59 incidents | Temporary road event module and stall/restriction policies | Reject invalid sites, prove continuous transitions, bypass, spillback abort and clean release. |

### Conflict prevention and review

- The lead alone edits shared integration points including CommuteGame, CommuteServices, Traffic, SurfaceFlow, FreewayFlow, Navigation, RouteOffers, TrafficBridge, benchmark entry points, shared tests, project settings, registration and this report. Workers request missing hooks with a failing example. No overlapping path assignments, unrelated refactors, staging, commits or branch changes by workers.
- Use one writer per file. Give each worker a separate test file and artifact directory. Stop writers before reviewing a stable integration snapshot. The lead checks the diff against assigned paths, integrates one change set at a time and makes issue-linked commits. Do not discard another worker's changes on conflict.
- The lead has exclusive control of Unity Editor, imports, batch mode, Edit Mode, Play Mode, builds and player runs. Confirm the previous process has released the project before starting the next operation. Freeze source edits during Unity validation. Serialize shared build outputs and timed benchmarks. Workers may run isolated pure simulation tests only with independent inputs, caches and outputs. Otherwise the lead queues and runs their checks.
- Use separate read-only agents for architecture, correctness and regression analysis. Reviewers cannot review their own work. Architecture review challenges dependency direction, extensibility and isolation. Correctness review traces budget, arbitration, safety and cleanup across powers. Regression review checks baseline equivalence, performance methodology, diagnostics and missing acceptance evidence. Each returns severity, file or fixture, reproduction, impact and suggested verification. The lead records dispositions, requires regression coverage for fixes and requests re-review of material changes.
- Each handoff identifies changed files, contract revision, tests run or deferred, results, artifacts, risks and outstanding decisions. The lead updates issue progress, preserves the first playable build and prepares one ready-for-review PR with separate Closes lines for #52 and each completed child. No merge before owner QA and explicit authorization.

### Subagent reporting

Append a row per assignment at dispatch and update at handoff or interruption. Record agent/session ID, role, issue, scope, revision, start/end UTC, elapsed seconds, model, reasoning effort, CLI version where available, status, evidence and review disposition. Record usage source and input, cached input, output, reasoning and total tokens when observable. Mark missing figures unavailable. Keep the lead session and worker records distinct.

Use non-overlapping deltas for resumed tasks. Count parallel elapsed time once for wall-clock reporting. Report worker time separately. Do not add worker tokens to parent totals unless the counters are demonstrably disjoint. Keep cached input and reasoning as subsets and account-wide limits separate. Include reconciled totals and any coverage gaps in the final PR.

## #53 | Extensible simulation core

Keep the engine in Assets/Simulation, shared by Unity and TrafficBench. Unity owns composition, input and rendering. A module registers one or more power definitions by stable versioned ID before a commute. Freeze sorted registrations, validate uniqueness, bounds and capability requirements. Store immutable defaults separately from per-run state. Each definition supplies display metadata, tuning schema, opportunity subscriptions, probability and severity curves, cost, duration, cooldown, target limits and conflict claims. No central power enum or type switch.

A module can register its own read-only sensors, typed opportunity payloads and domain adapter. A sensor emits stable target references and a tick window. A power proposes without mutation, validates against live domain capabilities, then requests a scoped effect handle from the owning system. Handles expose pending, applied, changed, finished and cancellation results. Common events carry IDs, location, values, reason and timing plus optional typed details. The scheduler only understands timing, claims, eligibility results and accounting. The UI and export enumerate definitions and events. No reflection or scene scans in the hot path.

For example, a future crossing module can publish an approaching crossing, claim its segment and request a safe hold from its own crossing controller. Parking, motorcycles, named NPCs, pedestrians, animals and trains can supply different sensors, target types and safety rules through the same contract. No assets, actors, mechanics or placeholder powers for those systems, police breaks or event traffic. Prove extensibility with a test-only module introducing a new target and sensor, including automatic UI, Solo, replay and cleanup.

### Lifecycle and economy

1. At each simulation boundary apply queued commands in recorded order, retire expired or invalid handles and replenish points. Use integer ticks and fixed-point credits with a remainder. Balance grows by regeneration per second times 0.05, capped at capacity. Start with a configured fraction, clamp on preset changes, never refill by moving a slider.
2. On a discrete opportunity, filter by enable, intensity, validity, safety, relief, repeats, cooldowns, available points and claims. Roll once per power and opportunity, independent of candidate count. Use a specified stable hash/PRNG keyed by run seed, power ID, opportunity identity and purpose. Separate arbitration, target and severity draws. Never consume traffic RNG for Director decisions.
3. Rank passing proposals by situational fit, novelty and urgency with seeded tie breaks and stable IDs. Reserve claims and quoted cost atomically. Enforce global, category, location and target caps, including pending work. No overlapping contradictory overrides or stacked blockage of escape paths.
4. Recheck immediately before application. Pending requests time out. Charge once on confirmed application, release reservations on failure, log actual magnitude and start the duration then. Use base cost plus severity, footprint and duration premiums. Cooldown begins at release. A failed attempt consumes its opportunity, never points. Distinguish unsuccessful execution from an ineligible candidate.
5. On expiry, target reuse, displacement, unsafe queue growth, route invalidation where applicable, clear, disable, arrival or restart, cancel owned changes idempotently. Track driver ID plus trip generation. Remove modifiers without overwriting newer tuning. Drain committed maneuvers and phases safely, retaining claims through release. Natural queues may outlive effects. Restart discards all handles, histories, overrides, commands, RNG state and feed. Verify no stale references.

Independent 0–100 intensity and population controls. Presets are 0 God on vacation, 25 Mild inconvenience, 50 Typical Tuesday, 75 God hates you and 100 Biblical punishment. Interpolate tuned capacity, regeneration, probability and severity ceilings between anchors. Normal chance is the clamped product of per-power curve, context, novelty and relief factors. Higher intensity buys more frequent and stronger plausible effects. Safety limits never scale. Zero blocks all new starts including manual ones and retires existing effects safely. Disabled bypasses sensing and draws after cleanup. Calibrate values in #61.

## #54 | Opportunity detection

Use player lane, road, progress, speed and direction, recent confirmed same-road lane changes, explicit route decisions, actual legal legs, junction and merge approaches, queue deltas, remaining time and actual travel time. Slack equals time remaining less actual seconds to destination. Treat missing ETA as unknown. Suppress deadline-based escalation in that case. Debounce lane jitter and distinguish connectors, recovery and ordinary road transitions from choices. Emit once on entry or threshold crossing with hysteresis and a bounded expiry. Revalidate at execution.

Favor ironic situations such as joining a moving lane just as its leader hesitates. Increase pressure when comfortably ahead. Protect some successful choices with quiet windows and repeat limits. Reduce pressure when late and veto severe effects when recovery is implausible. Never compute a delay to ensure a miss. Use bounded nearby lane queries and cached corridor summaries, no per-power full fleet scans or per-tick graph searches.

## Domain integration and acceptance

Register independently selectable actions separately, especially demand versus signals, stale reports versus bad offers, and stalls versus restrictions. A coordinated lane pace change can own two vehicles as one intervention. Publish the registry inventory with the test results.

| Issue | Application and release | Evidence required |
| --- | --- | --- |
| #55 | Weight legal origin/gateway and destination pairs at normal trip creation, or bias legal next routes at existing decision points. Reject visible new placements, saturated receiving lanes, loops and inaccessible destinations. Keep population target, occupancy checks and trip lifecycle authoritative. Remove bias on release, let committed trips finish. | Prove legal connectivity, no relocation, population compliance and real changes in corridor counts, actual GPS samples, queue peaks, discharge and trip completions. Include low demand and no valid origin. |
| #56 | Apply bounded desired speed, hesitation, gap preference, lane-change incentive and merge yielding modifiers before normal Traffic, SurfaceFlow and FreewayFlow safety checks. Prefer reachable leaders ahead in the new and former lane. Preserve minimum gaps, acceleration, braking, occupancy, connectors and elevation. Ease out modifiers. | Seeded cut-in, lane switch, merge, blocked gap, target retirement and expiry cases. Check continuous trajectories and both frustrated and successful switches. |
| #57 | Replace the unconditional pending 80-tick shift with owned requests at valid cycle boundaries. Compose with DemandSignalShift under one clamp. Check approach direction, protected lefts, minimum greens, clearance, maximum red and starvation limits. Keep SignalFor, movement permissions, priority, rendered lights and delay observations consistent. Cancel pending requests or finish the committed phase safely. | Exhaust boundary ticks and conflicting movements, include coordinated diamond signals, demand saturation, cancellation and repeated requests. Record requested versus applied ticks, maximum waits, discharge and return to normal. |
| #58 | Decorate ITrafficReportingProvider with bounded same-commute sample history and finite, plausible report adjustments. WithCosts preserves speed and queue fields, so extend report derivation where those fields must change consistently. Generate misleading legal alternatives through RouteOffers with perceived savings, divergence lead time, preference and revision checks. Never silently accept. Restore honest reporting and invalidate stale deceptive cards safely. | Check stale age, true versus displayed values, offer acceptance, rejection, ignoring, expiry, rerouting, manual preferences, arrival and reset. Compare identical physical inputs across truthful and altered reports with identical non-GPS decisions and accounting. |
| #59 | Use a reusable temporary road event with approach, gradual slowdown or entry restriction, hold and release. Select an existing eligible car or a clear segment with legal bypass, stopping sight distance and downstream room. Let committed occupants clear. Feed restrictions into real occupancy, routing and observations. Abort early on spillback or lost escape path. Resume through ordinary acceleration and merge rules. | Reject blind, occupied or sole-exit targets. Exercise queues, legal bypass, rerouting, recovery under load, concurrent claims, cancellation and restart. No pop-in, phantom occupants or persistent closures. |

GPS effects participate in shared budgeting, so compare provider-only changes with the same scheduled charges and offers ignored to isolate leaks. Separately measure legitimate divergence from spending or accepted choices. Preserve RouteOffers' existing unscaled response clock. Record the clock inputs and response order for replay instead of changing real response windows during acceleration. Use simulation timestamps for all Director events.

## #60 | Controls, evidence and replay

- Proposed F9 God menu, independent of pause and existing panels. Display seed, tick, enable, intensity, density, points/reservations, regeneration, actual and perceived ETA, slack, opportunities and blockers, active targets, costs, remaining time and cooldowns. Preserve steering and offer controls. Clear cancels pending and active effects. Disable also prevents starts. Reset reproduces a fresh commute.
- Generate rows for every registered ID showing normal and effective probability, override status, tuning and Trigger Now. Explicit override replaces the final chance. Zero never passes automatically, 100 always passes an eligible check. Neither guarantees arbitration. Solo sets one to 100 and all others to zero. Disable All and Max All set all automatic chances. Restore Defaults removes overrides and bypasses. Distinguish already active effects from new starts.
- Unlimited budget and ignore cooldown are independent debug switches, initially off. Record nominal and charged costs. Neither bypasses safety, hard relief limits or concurrency. Trigger Now bypasses only automatic chance, queues one bounded request for the next eligible opportunity and displays blockers or timeout. Global disable and intensity zero win. Record command tick, sequence and changes. Restart clears all debug overrides.
- Keep a bounded chronological scrollable feed even while closed, plus active state and a separate rejection summary. Default-on compact nonmodal toasts only while open. Record start, material change, completion/expiry, cancellation and failed execution distinctly. Include tick and commute time, action, road/lane/junction or coordinates, relative position, affected IDs, reason, cost, duration and true/reported GPS values. Never toast rejections as actions. Feed and export receive events before toast throttling. Mark retention limits, sequence gaps and truncation explicitly.
- Export version, seed, configuration, registry fingerprint, timed inputs, relevant opportunity context, decisions and lifecycle hashes. Replay with recorded player observations and commands against the same initial fixture. Compare first divergence by tick. Mark partial traces when the start is unavailable. Do not promise bit-identical Unity physics across machines.
- Automate Solo for every power from a clean state, 0/100, both bypasses separately and together, manual blocked/success cases, restoration, restart, synthetic registration, simultaneous events, close/reopen, accelerated expiry, feed overflow, export and replay. Verify keyboard focus, mouse hit areas and no normal-game spoilers in Play Mode and human QA.

## #61 | Validation and tuning gates

1. Before edits run Release TrafficBench, generated and regional reachability, layout/clearance and movement checks, Edit Mode and Play Mode, and matching Windows smoke fixtures. Preserve the six prior steady/obstruction hashes from docs/sprint-2-5/plan.md. Compare current main, disabled and enabled-zero tick state, RNG, traffic hashes, navigation, offers and diagnostic output. Record any pre-existing mismatch separately.
2. Unit-test budget conservation, cap, regeneration, probability boundaries, duplicate IDs, order independence, cooldown boundary ticks, conflict resolution, failure rollback, safe release and reset. Exercise missing routes, off-road, paused, single-step, accelerated and arrival ticks. Run domain scenarios above and full suites after integration.
3. Screen all 15 intensity/population combinations at 1,000, 3,000 and 5,000 with common seed, route, input and deadline fixtures. Repeat matched seeds and alternate route strategies at the extremes and middle, including real physical commutes and honest/hostile GPS. Run 30 simulated minute accelerated audits at zero and maximum for each density plus midpoint stress cases. Include a matched 1x comparison at representative density. Expand anomalous cells and rerun held-out seeds after tuning.
4. Measure eligible attempts, starts, veto reasons, spending, idle time, repeat concentration, severity, ETA error, slack, arrival and successful choices. Compare matched distributions, not a forced monotonic result on every drive. Require clearly greater pressure at 100 with achievable wins and beneficial choices. Check collisions, braking, trajectories, elevation, occupancy, lifecycle, queue recovery and residual effects after forced drain. Investigate every new invariant failure or unrecovered queue.
5. Match hardware, build, launch flags, warm-up, density and camera. Compare simulation throughput, tick and frame median/p95/p99, routing time, allocations and memory growth with debug closed and open. Reuse buffers, index active targets, keep histories bounded and format UI text on demand. Repeat regressions outside baseline variation and resolve or report them explicitly. Save compact summaries, hashes and bounded failure traces.
6. Notify the owner immediately on the first playable Windows executable, preferably 2564 x 990. Preserve it and earlier fixtures, use separate directories for later builds. Verify launch, restart, F2–F9, tuning, offer responses, physical commutes, menu visibility and recovery. Report exact paths, measured results, unresolved failures and pending human QA separately. Only after merge prune superseded builds for this PR and retain the latest verified build.

## Session metrics

Local Codex session metadata and cumulative token_count checkpoint at 2026-12-15T16:35:07.242Z, 232.598 seconds since 2026-12-15T16:31:14.644Z. Input 319500 tokens (includes 299751 cached), output 5160 tokens (includes 16 reasoning), total 324660 tokens. Account-wide five-hour 6.0% used, reset 2026-12-15 21:21:48Z. Weekly 1.0% used, reset 2026-12-22 16:21:48Z. Excludes later work and final response. Replace with a newer cumulative snapshot if available, do not sum. Plan drafted, next step owner approval.

### Revision 2 checkpoint | 2026-12-15 | same session and branch

Amended #52 and #53–61 planning with delegation, file ownership, serial Unity operations, independent reviews, integration gates and worker accounting. No subagents dispatched. No implementation, commits, tests, benchmarks or builds. Awaiting owner approval.

Local Codex token_count at 2026-12-15T16:38:58.775Z, 464.131 seconds elapsed since session start. This cumulative snapshot supersedes the earlier checkpoint for aggregation. Input 463579 tokens (including 435177 cached), output 12240 tokens (including 30 reasoning), total 475819 tokens. Account-wide five-hour 8.0% used, reset 2026-12-15 21:21:48Z. Weekly 1.0% used, reset 2026-12-22 16:21:48Z. Final response excluded.


### G0 | 2026-12-15 | epic/52-god-hates-you

Owner approved Revision 2 and the three additions. Same lead session as above. Created sprint-3 from confirmed origin/main 9f80396. Independent read-only architecture agent /root/architecture reviewed G1 against that revision during baseline imports. Accepted findings on warmup-relative timing, truth-only sensing, phase latching, extended trips, observer-only audits and controlled stopping. No worker edits. Usage reconciliation pending. Baseline Release build, world checks, regional movements, layout and routing passed. Unity suites running.

### G1–G4 | 2026-12-15 | epic/52-god-hates-you

- Baseline 9f80396 passed Unity 64/64 Edit Mode and 19/19 Play Mode, no skips. The older documented six hashes predate merged changes including c5270a5. Fresh generated city hashes in Logs/base-bench.txt are 0f666280, 4e1e7f4a, e1487a53, 2f950f41, 6c25dc37, 06dbfd85. Keep both as revision-specific evidence.
- G1 427a47b passed isolated synthetic crossing proof, reversed registration, rollback, disable, bypass and Clear and Solo. G2 3fab13e and 4f44b12 added truthful sensing, tools and the matched benchmark. A regional paired 15s trial plus 50s release matched traffic and GPS hashes for zero and disabled.
- G3 d8ae6f8, 32a6af6, 78141c1 and 9b59351 integrated #55, #56 and #58. Solo smoke runs produced 6 demand, 5 pace and 3 deceptive offer starts. Edit Mode 80/81. Merge test placed the only qualifying driver 1,015 m beyond its probe, outside the 260 m search window. Moved that fixture probe into range in 7be0290. Rerun pending. Correctness reviewer flagged delayed telemetry, validation clock and replay coverage for follow-up.
- G4 7be0290 and f254166 integrated signals, stalls and rolling restrictions. Release benchmark compiled cleanly. First Windows build requested at Builds/Sprint3-Early/BeThereInFive.exe. Solo matrix and cleanup checks underway. Owner QA and explicit merge approval outstanding.
- Worker ownership at handoff was architecture review #53, sensing #54, panel #60, fixtures #61, demand #55, behavior #56, deception #58, signals #57, incidents #59 and correctness review #53–60. Each completed its isolated assignment. Simulation and presentation workers staged sources in ignored Logs/Proof for lead integration. Only the lead ran Unity. No new agent dispatch planned under current quota pressure. Lead continues integration and validation.
- Metadata from local Codex session_meta, turn_context and token_count. Each row is cumulative to its own last observed snapshot, UTC on 2026-12-15. No model or effort change observed. Persistent mode unavailable. Counters may overlap so do not sum. Account limits at lead checkpoint were 75% used over five hours (reset 21:21:48 UTC), 12% weekly (reset December 22 16:21:48 UTC).

| Role | Session | Model, effort, CLI | UTC start, snapshot, elapsed s | Input, cached subset, output, reasoning subset, total tokens |
|---|---|---|---|---|
| lead | 01a27a8b-3acf-79e3-a3f8-678e7800180e | gpt-6.3-astra medium 0.177.4 | 16:31:14 16:53:58 1364 | 7520271 7406631 31159 857 7551430 |
| architecture | 01a27a96-74be-73b0-ab65-faef153f0989 | gpt-6.3-astra medium 0.177.4 | 16:43:30 16:44:17 47 | 484376 456907 1106 24 485482 |
| sensing | 01a27a99-fc34-7d11-a910-1738e9fc46b0 | gpt-6.3-astra medium 0.177.4 | 16:47:21 16:48:57 96 | 861780 835160 3360 265 865140 |
| panel | 01a27a9a-17d8-7cc0-b453-38d73a8d8c80 | gpt-6.3-astra medium 0.177.4 | 16:47:28 16:49:34 125 | 980062 949683 4914 312 984976 |
| fixtures | 01a27a9a-3261-7452-8cbf-929cdcc42ef7 | gpt-6.3-astra medium 0.177.4 | 16:47:35 16:49:34 119 | 987239 956604 4195 278 991434 |
| demand | 01a27a9c-0413-7503-9d50-3e606463c4af | gpt-6.3-astra medium 0.177.4 | 16:49:34 16:52:06 152 | 1669453 1642698 4774 840 1674227 |
| behavior | 01a27a9c-1dad-7a50-be50-0b8c82fdd7a3 | gpt-6.3-astra medium 0.177.4 | 16:49:41 16:51:25 104 | 928060 904286 3895 184 931955 |
| deception | 01a27a9c-4133-7a12-91d8-647810e8ad82 | gpt-6.3-astra medium 0.177.4 | 16:49:50 16:51:51 121 | 1313455 1281565 4025 560 1317480 |
| signals | 01a27a9e-1014-7ff2-aa44-0ef25d6372c3 | gpt-6.3-astra medium 0.177.4 | 16:51:48 16:53:15 86 | 1057085 1035139 3151 136 1060236 |
| incidents | 01a27a9e-4328-7272-83c3-57b01a7abb0d | gpt-6.3-astra medium 0.177.4 | 16:52:01 16:53:25 83 | 949620 927437 3181 80 952801 |
| correctness | 01a27a9e-9f6d-7513-8c4e-1bff535cf238 | gpt-6.3-astra medium 0.177.4 | 16:52:25 16:53:09 44 | 989753 962679 1011 104 990764 |

### G5 validation checkpoint | 2026-12-15 | b6e62a6

The owner received Builds/Sprint3-Early/BeThereInFive.exe immediately after the first build. Keep it intact. Builds/Sprint3-Review/BeThereInFive.exe is the second build. Both use the existing 2564 x 990 window default. No merge or build cleanup authorized.

- Correctness review led to a validation offer clock, activation reason capture, nominal versus charged accounting on cancellation, cooldown preflight, a same-fixture debug command importer and an export round-trip test. The replay fixture uses recorded simulation ticks and an identical seed, registry and physical inputs. Partial histories are rejected. Export is diagnostic evidence, not a whole Unity scene recording. Live Unity input and offer responses must be matched separately. The G5 read-only regression reviewer flagged that the observer-only audit uses a virtual probe when enabled. Use the paired TrafficBench probe for zero/disabled comparisons and physical drives for player interactions.
- Unity passed 89/89 Edit Mode (Logs/g4.xml), 23/23 Play Mode (Logs/Sprint3-Review-PlayMode.xml), no skips. Windows smoke passed both phases, exit 0. Release TrafficBench compiled with no warnings or errors. Both cities, all regional movements and layout passed. All six current main traffic hashes matched. Fixed-spawn route query p50/p95 changed from 0.81/1.40 to 0.76/1.46 ms across 47 warm requests, unchanged sample cadence. Measurements include background load and should be treated as indicative.
- Seed 197 virtual arterial probe over 120 simulated seconds, 50 seconds drain. Initial starts at 1,000 NPCs and 25 intensity were 11 versus 13 at 50. Scaled chance toward the low end and extended quiet windows. Revised intervention starts follow. Every cell passed trajectory, transition, population and cleanup checks. No strict monotonicity asserted for individual drives.

| NPCs | 0 | 25 | 50 | 75 | 100 |
|---|---|---|---|---|---|
| 1000 | 0 | 3 | 8 | 12 | 16 |
| 3000 | 0 | 2 | 9 | 13 | 15 |
| 5000 | 0 | 1 | 4 | 3 | 5 |

High congestion can trigger gameplay relief. At 5,000 NPCs, active time including reservations rose from 23.8% to 32.2% between 50 and 75 despite fewer starts. Held-out backroads seed 311 replay matched. The early 12-power Solo pass used fresh Freeway probes with bypasses at intensity 100, 240 seconds each. Main replay and zero/disabled parity matched every tick.

#### Long simulation trials

First build, Freeway virtual probe, 1,800 simulated seconds plus 50 seconds drain. The tuning change after this build leaves the 0 and 100 endpoints unchanged. Middle trial used Backroads and predates curve tuning. Every run had zero trajectory jumps over 2.6 m/tick, zero illegal transitions under the fixture check and zero residual reservations or active powers after drain. TrafficBench checks do not substitute for Unity collision or elevation audits.

| Population and intensity | Starts | Journeys before clear | Tick p50 / p95 / p99 ms |
|---|---|---|---|
| 1000, 0 | 0 | 3020 | 0.541 / 0.799 / 1.379 |
| 1000, 100 | 204 | 2981 | 0.550 / 0.907 / 1.382 |
| 3000, 0 | 0 | 5825 | 1.746 / 2.155 / 2.773 |
| 3000, 50 | 80 | 5737 | 1.808 / 2.340 / 3.048 |
| 3000, 100 | 245 | 5936 | 1.823 / 2.323 / 2.871 |
| 5000, 0 | 0 | 7261 | 3.116 / 3.668 / 4.328 |
| 5000, 100 | 222 | 7368 | 3.111 / 3.638 / 4.207 |

#### Reproduction

Run from the epic worktree. Use the same hardware, camera, flags, density and build for comparisons. Logs/check-*.txt, Logs/long-*.txt and Logs/Sprint3-Review-*.log hold local evidence.

```powershell
dotnet build Tools/TrafficBench -c Release
$dll = 'Tools/TrafficBench/bin/Release/net8.0/TrafficBench.dll'
dotnet $dll --sprint-2 --director-review --matrix --seconds 120
dotnet $dll --sprint-2 --director-review --parity --seconds 60
dotnet $dll --sprint-2 --director-review --solos --probe-choice 1 --seconds 240
dotnet $dll --sprint-2 --director-review --replay --probe-choice 2 --traffic-seed 311 --density 3000 --seconds 180
dotnet $dll --sprint-2 --director-review --probe-choice 1 --density 5000 --intensity 100 --seconds 1800
```

For a Windows physical test use -batchmode -nographics -screen-width 2564 -screen-height 990 -commute-drive 1 -commute-density 1000 -commute-time 50 -commute-director -commute-intensity 100. Substitute 0 for intensity in the control. Use -commute-audit 1800 instead of -commute-drive 1 for the observer-only audit. Preserve separate log paths. The automated freeway control stalled after 2907 m, while Freeway 100 and Arterial 75 arrived at 627.3 s and 728.1 s. Previous build comparison pending.

### G5 final evidence and handoff | 2026-12-15 | epic/52-god-hates-you

Validated code b6e62a6. Follow-up edits are documentation and end-of-file whitespace. No child is waiting on an implementation worker. All 11 release checks returned 0 in Logs/checks.txt, including the second 12/12 Solo sweep and held-out replay. The independent regression review used a small fresh context after an account limit check. It confirmed no specific disabled-mode regression in its inspected diff, and explicitly could not verify the proof fixture within its review scope. The lead ran the proof tests and reviewed results. All workers have finished.

#### Windows QA

Use Builds/Sprint3-Review/BeThereInFive.exe. Do not replace Builds/Sprint3-Early or prior sprint fixtures. No ZIP produced. Automated builds used Unity 6000.6.12f1. Human visual, input and balance approval are outstanding.

| Automated physical drive | Intensity | Result |
|---|---|---|
| Freeway, 1,000 | 0 | Stalled after 2,907 m at 452.6 s, three incidents and one recovery. The preserved Sprint25-Cut-In-QA build failed at the same distance, time and physics step count. Crossings differed by six. |
| Freeway, 1,000 | 100 | Arrived at 627.3 s before the 900 s deadline, two incidents and two recoveries. |
| Arterial, 1,000 | 75 | Arrived at 728.1 s, one incident and one recovery. |
| Backroads, 1,000 | 50 | Timed out at 1,100 s after 6,775.5 m, still moving at the last progress sample. No incidents or recoveries. |
| Backroads, 1,000 | 0 | Failed at 341.3 s after 1,580.9 m and 16 reversing maneuvers. No incidents or recoveries. |

These are scripted driver outcomes. They establish that an on-time win remains possible. They do not establish a human win rate or attribute collisions to an individual power. Both zero-intensity failures and the Backroads timeout remain visible QA limitations.

- Windows 30-minute observer audit at 3,000 NPCs passed at 0 and 100. At 100, 75 interventions began, 6,249 trips finished, 754 vehicles were stopped at the end and managed memory was 40 MiB. At 0, 6,127 trips finished with 801 stopped. Both recorded zero unsupported vehicles, elevation errors, visible removals, proxy errors and incidents. Both reached a maximum stop of 1,783.7 seconds, increasing continuously at each checkpoint. This is unresolved and reproducible without interventions. The audit cannot establish that every queue recovers.
- At 1,000 NPCs the 60-second 1x versus accelerated audit matched 9 starts, 226 trips, 78 stopped, maximum stop 31.4 s, 77 visible and 397 freeway vehicles. Wall times 61.0 s and 5.6 s. Batch mode does not measure representative rendered frame performance. Debug-open versus closed frame cost and real driving feel remain for interactive QA.
- Compare Logs/Sprint3-Review-QA.txt, Logs/Sprint25-baseline.log, Logs/Sprint3-Review-drive-*.log, Logs/Sprint3-Review-backcontrol.log, Logs/Sprint3-Review-audit*.log and Logs/Sprint3-Review-control.log locally. No raw logs or executables are committed.

#### Owner QA checklist

1. Launch the review executable, drive with F9 closed and check GPS and F2–F8. Open F9 while driving. Confirm that the overlay leaves steering, offers and map controls usable.
2. Keep population fixed, compare 0 and 100. Use Clear and Solo for each row. Trigger Now queues until a suitable opportunity. A constrained merge or signal may require a different road or a complete signal cycle. Check the blocker field and draining effects.
3. Test Ignore relief when late, separately from Unlimited points and Ignore cooldown. Disable and clear. Check that ordinary traffic recovers without abrupt movement or unsafe signal changes.
4. Compare true and reported ETA. Accept and decline separate offers. Close and reopen F9, inspect the scrollable feed and export. Restart and verify that overrides and old effects are gone.
5. Report any severe braking, disappearing traffic, long stops, controls obscured or unusable, or reproducible unfair route decisions with seed, density, intensity and simulation tick. Merge requires human QA and explicit approval.

#### Final cumulative usage checkpoint

Read-only local metadata, same units as the earlier table. Replace earlier snapshots with these rows for accounting. The lead cumulative row alone is the non-overlapping session subtotal. Worker counters may already contribute to inherited context and are shown separately, never added to the lead. Parallel wall times are not summed. Rate snapshots describe the account. At this checkpoint 91% of the five-hour allowance was used (reset December 15 21:21:48 UTC) and 14% weekly (reset December 22 16:21:48 UTC). This excludes the final documentation commit, PR creation and response. No future resume or merge scheduled.

| Role | Session | Model, effort, CLI | UTC start, snapshot, elapsed s | Input, cached subset, output, reasoning subset, total tokens |
|---|---|---|---|---|
| lead | 01a27a8b-3acf-79e3-a3f8-678e7800180e | gpt-6.3-astra medium 0.177.4 | 16:31:14 17:26:02 3288 | 12414751 12275967 43864 2218 12458615 |
| architecture | 01a27a96-74be-73b0-ab65-faef153f0989 | gpt-6.3-astra medium 0.177.4 | 16:43:30 16:44:17 47 | 484376 456907 1106 24 485482 |
| sensing | 01a27a99-fc34-7d11-a910-1738e9fc46b0 | gpt-6.3-astra medium 0.177.4 | 16:47:21 16:48:57 96 | 861780 835160 3360 265 865140 |
| panel | 01a27a9a-17d8-7cc0-b453-38d73a8d8c80 | gpt-6.3-astra medium 0.177.4 | 16:47:28 16:49:34 125 | 980062 949683 4914 312 984976 |
| fixtures | 01a27a9a-3261-7452-8cbf-929cdcc42ef7 | gpt-6.3-astra medium 0.177.4 | 16:47:35 16:49:34 119 | 987239 956604 4195 278 991434 |
| demand | 01a27a9c-0413-7503-9d50-3e606463c4af | gpt-6.3-astra medium 0.177.4 | 16:49:34 16:52:06 152 | 1669453 1642698 4774 840 1674227 |
| behavior | 01a27a9c-1dad-7a50-be50-0b8c82fdd7a3 | gpt-6.3-astra medium 0.177.4 | 16:49:41 16:51:25 104 | 928060 904286 3895 184 931955 |
| deception | 01a27a9c-4133-7a12-91d8-647810e8ad82 | gpt-6.3-astra medium 0.177.4 | 16:49:50 16:51:51 121 | 1313455 1281565 4025 560 1317480 |
| signals | 01a27a9e-1014-7ff2-aa44-0ef25d6372c3 | gpt-6.3-astra medium 0.177.4 | 16:51:48 16:53:15 86 | 1057085 1035139 3151 136 1060236 |
| incidents | 01a27a9e-4328-7272-83c3-57b01a7abb0d | gpt-6.3-astra medium 0.177.4 | 16:52:01 16:53:25 83 | 949620 927437 3181 80 952801 |
| correctness | 01a27a9e-9f6d-7513-8c4e-1bff535cf238 | gpt-6.3-astra medium 0.177.4 | 16:52:25 16:53:09 44 | 989753 962679 1011 104 990764 |
| regression | 01a27aa3-170f-75c1-ae94-534c0fbf44b7 | gpt-6.3-astra medium 0.177.4 | 16:57:18 16:57:34 16 | 44612 28090 317 8 44929 |
