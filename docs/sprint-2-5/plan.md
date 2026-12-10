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
- #38 implements lane-level guidance and recovery in `Publish legal route guidance and recovery (#38)`. `Navigation.Status`, `RemainingTripMeters`, `UpcomingManeuver`, and `FollowingManeuver` describe the same `ActiveRoute` as the ETA. Each maneuver exposes kind, arrow, road or exit label, source and target lane, and distance in meters from the current pose. A connector maneuver in progress has zero distance to its start. The remaining trip still includes its untraveled connector length. Lane-change distance uses a diagonal approximation between the parallel lanes.
- #38 keeps the selected itinerary through cost updates, resumes its feasible remainder after a lost match or reposition, and searches immediately with the selected preference after a missed movement. Restart starts a new itinerary with the selected preference. Reproduction teleports, junction jumps and successful Backspace recovery republish from the new pose, including under diagnostic hold. An arrival maneuver leads to the final approach. The commute's existing slow-in-zone rule confirms arrival and clears the route, ETA and maneuvers.
- #38 validation passed all 41 Unity Edit Mode tests, focused Unity Play Mode checks for all 126 junctions under hold, recovery across six road surfaces, and restart and arrival. The earlier freeway divergence test treated the following maneuver as a connector even when the route's next action was a lane change. The corrected test verifies that action against the remaining legs and still checks same-tick legal recovery from the missed divergence. The TrafficBench Release build, generated and regional world checks, and regional layout audit passed. Standalone Windows driving and visual QA remain for the integration gate.
- #36 integrates the existing map, current and following maneuvers, ETA, remaining distance and the three route preferences in one GPS panel. The default is 27% of window width at the tested resolutions. HUD size buttons save 80–130% in `Commute.NavigationHud.Scale`. The map and guidance sit side by side in wide windows and stack in compact windows. Speed, the commute clock, arrival and recovery notices, and restart/test-track controls share the left status panel. F2 and F3/F4 share the remaining left column and scroll when needed. Keys 1/2/3 still select Arterial/Freeway/Backroads. M expands the map, and Escape closes the expanded view.
- #36 visual feedback found that rotated IMGUI drawing moved parts of the maneuver arrows outside the GPS at 2564 × 990. The HUD now renders cached procedural arrows for upcoming and following maneuvers. Live Windows captures confirmed the startup left turn and following right at 2564 × 990, a right exit at D1 at 1280 × 720, and a right fork with a following left at 1024 × 576. The compact player also showed the updated route and ETA after button selection. A separate launch restored 110% after changing size in the previous player. The prior Windows build was preserved.
- #36 validation passed seven focused Play Mode cases covering five viewport sizes, normal and expanded map layouts, size limits, the size preference, and the existing restart/throttle check. Default panel widths are about 692, 346, and 276 pixels at 2564 × 990, 1280 × 720, and 1024 × 576. A held junction jump refreshed the active route and guidance in the compact player. A zero-traffic drive capped at 60 simulated seconds produced normal and expanded 1280 × 720 QA captures. The full drive matrix and interactive debug/traffic pass remain with #42.
- #36 Windows handoff is `Builds/Issue36-HudFinal/BeThereInFive.exe`. The live HUD and map-only QA captures are in `Builds/Issue36-Captures`. Earlier builds remain in their separate directories.
- #37 draws simplified local/collector, arterial, ramp and freeway centerlines. It detects crossings by height and uses a short upper-road outline to break the lower stroke at an overpass. The mint route follows the remaining `Navigation.ActiveRoute`, including lane changes and legal connectors. The route can briefly pass behind an overpass outline. The player arrow shows heading, and the Work marker moves to the edge in the destination's direction when it is off-screen.
- #37 colors each centerline by its slowest reported lane in either direction. Slow and heavy start at 1.22× and 1.65× free-flow travel time after subtracting scheduled signal delay. Queueing and provider adjustments remain in the comparison. The local view defaults to heading up and smoothly widens from 650 to 2,050 m with speed. The map buttons offer five manual widths, automatic zoom and north up. M or the map button opens the north-up city overview and preserves the local settings on return.
- #37 uses a fixed 512 × 512 raster, with visible-segment clipping, cached roads and a 15 Hz moving-view refresh. Route selections and reported samples can refresh immediately. Live and screenshot maps share the same drawing code. The 1280 × 720 drive and audit captures still composite the map into the camera frame through `MapPixels()`.
- #37 validation passed 41 Edit Mode and 16 Play Mode tests on the initial build. All eight focused map and HUD tests passed again with the final rendering changes, including reported congestion, route progress, overpass masking and composite bounds. The live player showed manual zoom, both orientations, the city button and all three preferences. The M handler remains in place. Keyboard injection did not independently verify it in the standalone player.
- #37 Windows handoff is `Builds/Issue37-MapFinal/BeThereInFive.exe`. Local and full-city captures for all three preferences and the node 36 audit captures are in `Builds/Issue37-FinalCaptures`. The capture drives stopped at their planned 60-second simulation cap. The audit reported the same 0.554 m NPC elevation mismatch on the final player and `Issue36-HudFinal`. Full commutes, the traffic matrix and performance profiling remain with #42. #40 is next in the approved sequence.
- #40 can draw a card in `NavigationHudLayout.Offer` under the same `UiScale` as the HUD. It is a 112-unit-high rectangle immediately below the panel, with the same width and a 10-unit gap. The layout budgets for this rectangle at either map size, including compact windows, without displacing the HUD. When no offer is active, leave the space transparent. Draw only the offer's own controls so driving and the left-side diagnostics remain available.
- #40 can call `FindFastestRoute` at its offer cadence. After matching and updating the latest pose, use `RevalidateRoute` to get a currently feasible candidate, compare both plans with `EstimateRouteSeconds` on the same `ReportedTraffic` sample, and call `TryActivateAlternative` on acceptance. A successful activation retains the selected preference for recovery. Compare road itineraries for offer identity because route snapshots also carry current progress. Offer thresholds, expiry, provenance and acceptance UI belong to #40.
- The ETA uses cycle-average approach delay and a two-second queue headway. The model works from sampled lane pace and counts overlapping stopped-car delay once. Provider cost adjustments apply to the traveled fraction of their lane. Lane-change feasibility uses geometry and road speeds, with live gap selection left to driving. Preferences can converge on shared corridors. The Windows drive validator consumes planned connectors and lane changes. A live Windows playthrough remains part of the later integration gate.

## Resume checkpoint — 2026-12-09

- Reviewed and completed #41 (918a6c2), #39 (ce14ad3), #38 (e7886d8), #36 (a0696e4), and #37 (ccb5b0e). Posted GitHub progress on each completed ticket. Keep all seven issues open for the integrated PR.
- No subagent is active. The owner has the preserved Windows visual QA build at Builds/Issue37-MapFinal/BeThereInFive.exe. Wait for the owner's visual QA approval before starting #40. The earlier arrow-verified build is Builds/Issue36-HudFinal/BeThereInFive.exe. Neither build may be overwritten.
- #37 final map/HUD tests passed 8/8. Before final display tuning, full suites passed 41 Edit Mode and 16 Play Mode. Check the physical M key and visual legibility at crossings in owner QA. The NPC elevation discrepancy in the optional audit also reproduced in the preserved #36 build. Keep it in the regression notes.
- On visual approval, spawn one fresh #40 agent. Review and record its handoff, then spawn one fresh #42 agent and then a separate integration agent. Deliver a fresh playable Windows build and one ready-for-review PR. Human QA and explicit approval are still required before merge.
- An unattended restart was investigated. The current Codex thread exists locally and the installed CLI supports explicit session-ID resume. No scheduled task was registered. A scheduled launch must check this checkpoint and its approval gates, attempt once with the current ChatGPT login and normal permissions, log its outcome, and stop if the account reports its usage limit. Owner reported reset at 7:36 PM Pacific. A 7:35 PM attempt can be rejected, so 7:37 PM was proposed for a single attempt.

### One-time resume task

- Owner confirmed registration for 2026-12-09 at 7:37 PM Pacific. Windows task TrafficGame-Sprint25-Resume is Ready with a single trigger and zero retries. It runs under the signed-in Windows account and uses the existing Codex login.
- The launcher and local logs are in %LOCALAPPDATA%/TrafficGame/Sprint25Resume. The launcher requires the epic branch, a clean worktree and a visual-qa-approved.json file with approved set to true, head set to the approved current commit, and nextIssue set to 40. Only record that file after explicit owner approval and when the scheduled task should take over from an inactive orchestrator. A missing or stale approval file skips the run without launching Codex. A preflight test verified the missing-approval path.
- The scheduler is independent of this session. A sleeping or signed-out PC can miss the trigger. Do not reschedule automatically after a missed trigger or a usage limit. The separately gated merge still requires explicit owner approval.

### Owner visual approval and scheduled handoff

- Owner approved the intermediate visual QA build and requested two finishing adjustments. The default local map span starts at 750 m (the next wider manual step from the old 650 m start), retains speed-aware zoom up to 2,050 m, and keeps the existing manual steps. Windows defaults to a 2564 × 990 window.
- The focused auto-zoom Play Mode test passed. A Windows build succeeded and reached gameplay readiness. Win32 measured a 2564 × 990 client area on startup without resolution arguments. The updated build is Builds/VisualQA-Wide/BeThereInFive.exe and earlier handoffs are preserved.
- This checkpoint supersedes the pending visual approval entries above. No subagent is active. The one-time task is taking over at #40 and may proceed with the sequential plan. The final human QA and merge approval gates remain pending.

### Scheduled attempt outcome

- The 7:37 PM Pacific task fired, passed the approval checkpoint and exited with code 1. Codex reported that the original thread already had an active writer. No work ran and no retry is scheduled. This was a thread ownership failure. For any future exact-thread resume, close or otherwise release the original client/session first. A separately authorized session can instead use the explicit checkpoint if the original needs to stay open.
- Owner asked to resume in the original session. The visual approval and #40 handoff stand.

### #40 faster-route offers

- The GPS card shows both reported ETAs, estimated minutes saved, and the first road on the diverging corridor. Use the card buttons or F7 to accept and F8 to decline. The offer uses the existing HUD layout and scales with it.
- CommuteGame exposes four Inspector settings in seconds. The defaults are 15 seconds of savings, 30 seconds between an offer closing and the next offer, a 12-second expiry, and five seconds of lead time. Cooldown and expiry use unscaled play time. The fastest-route search runs at most once per new reported sample, subject to cooldown.
- Both ETAs are unweighted remaining travel seconds calculated from the same report. Lead time uses road and vehicle speeds without counting traffic waits. At the end of that window the alternative departure must still be reachable, including any required lane changes. A new card also reserves up to two seconds to respond before the lead-time limit. The first differing directed road and its remaining itinerary identify a corridor for the commute. A displayed corridor and the corridor left after acceptance are suppressed for the rest of that commute.
- Acceptance rematches the current car pose and revalidates the displayed route and its savings. Navigation publishes the route, ETA, distance and maneuvers together. The map refreshes on the route revision in the same frame. Decline and expiry retain the route. Missed-turn recovery still searches automatically with the chosen preference. Restart clears offer history and starts a fresh route with that preference. The F3 and F4 diagnostics show the offer outcome, reporting provider, and source ticks.
- The #40 Windows handoff is `Builds/Issue40-RouteOffersFinal/BeThereInFive.exe`. The build includes the approved 750 m startup zoom and 2564 × 990 window defaults from 08c73ac. Earlier build directories are preserved, including the first #40 handoff in `Builds/Issue40-RouteOffers`.
- Twelve focused Edit Mode cases passed. They cover legal acceptance and same-sample comparisons, stale pose and report rejection, preference and route persistence, expiry, deduplication, lead time and automatic recovery. TrafficBench Release compiled with zero warnings or errors. The final Windows player passed both standalone smoke phases, including a same-world restart with 300 NPCs.
- Nine focused Play Mode cases passed on the final source. The driving case held scripted throttle while a deterministic offer was visible and after invoking the shared HUD response handler. The existing restart and preference test also passed during development.
- #42 is the next ticket in the approved sequence. Standalone checks of the offer buttons and physical F7/F8 keys, the full commute matrix and integration performance checks remain open for that gate.

### #42 regression validation and Windows handoff

- Validation started at `152ea31` on `epic/35-recalculating`. The initial Windows player, `Builds/Issue42-QA-v1/BeThereInFive.exe`, was built from that revision and handed off after its 300-NPC smoke passed. Earlier build directories are preserved.
- The Windows registry's shipped size defaults were 2564 × 990. After the 1280 × 720 capture runs, an unqualified v1 launch reused that saved resolution. A second held v1 launch with explicit 2564 × 990 arguments measured a 2564 × 990 Win32 client area. Both reached gameplay with Medium traffic. The owner asked for the normal startup size to recover automatically. The Windows standalone now requests a 2564 × 990 window once before scene load on ordinary launches. Batch runs and explicit Unity width, height, fullscreen, window mode, popup and embedded-window arguments bypass the request.
- The corrected player is `Builds/Issue42-QA-v2/BeThereInFive.exe`. On v2, the explicit compact launch reached gameplay at 1280 × 720, exited normally and saved that size. The next launch took only a log path and reached gameplay at 2564 × 990. Another ordinary launch after the three v2 capture drives also reached 2564 × 990. Win32 `GetClientRect` measured the client size. The probes did not send keyboard or mouse input.
- Medium (3,000) and Heavy (5,000) passed the two-phase standalone smoke at seed 197 on both builds. The proving-ground throttle/brake phase moved 9.2 m. On v2 the same-world restart took 1,202 ms and 3,671 ms respectively, with 2,994 and 4,986 NPCs active and the player on lane 0. The corresponding v1 restart times were 1,182 ms and 3,640 ms. Smoke frame samples came from the Null graphics device.
- The three capture drives on each build selected Arterial, Freeway and Backroads and started with distinct 7,064 m, 7,431 m and 7,850 m itineraries. The 1280 × 720 local and expanded camera/map composites showed the expected common opening stretch and distinct full-city routes. Each run reached the planned 60 simulated seconds with zero incidents or recoveries and covered 436.6, 436.6 and 431.8 m respectively. The validator recorded `reason=time-limit` and exit 5 for each. These were screenshot checks without full arrivals or an autonomous density matrix.
- Focused regression coverage extends the existing sample-cadence and restart tests. The new Play Mode input case exercises 1/2/3, M/Escape and F2–F6 in the regional scene. The offer-driving case exercises F8 decline and F7 accept with a deterministic fixture. The initial Play Mode run passed 16/18 because two new virtual-keyboard cases hit Unity's Game View focus routing. The fixture now scopes the synthetic keyboard's input routing for batch and restores the original settings on disposal. Both focused cases then passed.
- Final Unity suites passed 51/51 Edit Mode and 18/18 Play Mode. The existing cases cover legal lane routes and maneuvers, travel costs and provider isolation, the offer lifecycle, 126 junction hops under hold, road recovery, and HUD layout at five viewport sizes from 800 × 600 to 2564 × 990. XML and editor logs are in `Logs/issue42-final-{EditMode,PlayMode}.{xml,log}`.
- The six steady/obstruction traffic hashes matched the earlier #41 baseline in `Logs/issue39-baseline-traffic.log`. Generated and regional bidirectional connectivity were 219/219 and 238/238. The regional layout audit found zero road pairs with below-clearance centerline crossings. All 53 regional movement definitions returned paths in the headless check.
- The Release routing benchmark held the car at the regional spawn and stepped real traffic. The initial report plus three preference searches took 11.75 ms at 2,999/3,000 active NPCs and 11.67 ms at 4,999/5,000. Across 47 warm fastest-route queries per run, p50/p95 were 1.30/1.50 ms and 1.40/1.66 ms respectively. The tool times the same search an eligible offer requests and repeats each query for measurement.
- At both densities the benchmark observed both inactive plans refresh at offsets 40, 80, 120, 160 and 200 ticks after startup, for 10 candidate searches across 10 simulated seconds. Reports refreshed on those same ticks. The offer path can add at most one search per new report, yielding a routine upper bound of three searches per two simulated seconds when eligible. Cooldown and pending offers can reduce that count. Preference switches and required recovery search immediately. Failed recovery searches are retried after 10 ticks if the player stays matched to the same lane.
- The optional NPC elevation audit was previously reproduced at node 36 on `Issue36-HudFinal` and `Issue37-MapFinal` at 300 NPCs. Both logged one 0.554 m mismatch for NPC 160, lane 505 to 507, after 10 simulated seconds. Evidence is in `Logs/issue37-audit-baseline36.log` and `Logs/issue37-final-audit.log`. World geometry and the optional audit were outside this pass.

#### Reproduction commands

Run from `C:/unity/traffic-game/sprint-2.5`. The Unity editor version was 6000.6.12f1.

```powershell
$unity = "$env:ProgramFiles/Unity/Hub/Editor/6000.6.12f1/Editor/Unity.exe"
Start-Process $unity -WindowStyle Hidden -Wait -PassThru -ArgumentList '-batchmode -nographics -projectPath C:/unity/traffic-game/sprint-2.5 -quit -executeMethod Commute.Editor.CommuteBuild.Windows -commute-build-path Builds/Issue42-QA-v1/BeThereInFive.exe -logFile Logs/issue42-build-v1.log'
$player = (Resolve-Path Builds/Issue42-QA-v1/BeThereInFive.exe).Path
Start-Process $player -WindowStyle Hidden -Wait -PassThru -ArgumentList '-commute-smoke -batchmode -nographics -logFile C:/unity/traffic-game/sprint-2.5/Logs/issue42-smoke-v1.log'
foreach ($density in 3000,5000) {
    Start-Process $player -WindowStyle Hidden -Wait -PassThru -ArgumentList "-commute-smoke -commute-smoke-density $density -batchmode -nographics -logFile C:/unity/traffic-game/sprint-2.5/Logs/issue42-smoke-$density.log"
}
foreach ($mode in 'EditMode','PlayMode') {
    Start-Process $unity -WindowStyle Hidden -Wait -PassThru -ArgumentList "-batchmode -nographics -projectPath C:/unity/traffic-game/sprint-2.5 -runTests -testPlatform $mode -testResults Logs/issue42-final-$mode.xml -logFile Logs/issue42-final-$mode.log"
}
$filter = '"Commute.Tests.PlayerTests.RegionalHudKeyboardControlsReachTheLiveGame;Commute.Tests.PlayerTests.RouteOfferResponseKeepsDrivingActive"'
Start-Process $unity -WindowStyle Hidden -Wait -PassThru -ArgumentList "-batchmode -nographics -projectPath C:/unity/traffic-game/sprint-2.5 -runTests -testPlatform PlayMode -testFilter $filter -testResults Logs/issue42-keyboard.xml -logFile Logs/issue42-keyboard.log"
dotnet build Tools/TrafficBench -c Release
dotnet run --no-build --project Tools/TrafficBench -c Release
dotnet run --no-build --project Tools/TrafficBench -c Release -- --world-only
dotnet run --no-build --project Tools/TrafficBench -c Release -- --sprint-2 --world-only
dotnet run --no-build --project Tools/TrafficBench -c Release -- --sprint-2 --layout-audit
dotnet run --no-build --project Tools/TrafficBench -c Release -- --sprint-2 --movements
foreach ($density in 3000,5000) {
    dotnet run --no-build --project Tools/TrafficBench -c Release -- --sprint-2 --routing-bench --density $density
}
foreach ($route in 'arterial','freeway','backroads') {
    & .\Tools\ValidateDrive.ps1 -Route $route -Density 0 -TimeScale 10 -SimSeconds 60 -StallSeconds 55 -TimeoutSeconds 100 -Player $player
}
Start-Process $unity -WindowStyle Hidden -Wait -PassThru -ArgumentList '-batchmode -nographics -projectPath C:/unity/traffic-game/sprint-2.5 -quit -executeMethod Commute.Editor.CommuteBuild.Windows -commute-build-path Builds/Issue42-QA-v2/BeThereInFive.exe -logFile Logs/issue42-build-v2.log'
$playerV2 = (Resolve-Path Builds/Issue42-QA-v2/BeThereInFive.exe).Path
& Logs/issue42-window-v2.ps1 -Player $playerV2 -LogName issue42-v2-compact -Screen '-screen-width 1280 -screen-height 720 -screen-fullscreen 0'
& Logs/issue42-window-v2.ps1 -Player $playerV2 -LogName issue42-v2-vanilla
foreach ($density in 3000,5000) {
    Start-Process $playerV2 -WindowStyle Hidden -Wait -PassThru -ArgumentList "-commute-smoke -commute-smoke-density $density -batchmode -nographics -logFile C:/unity/traffic-game/sprint-2.5/Logs/issue42-v2-smoke-$density.log"
}
$root = (Get-Location).Path
$routes = 'arterial','freeway','backroads'
for ($choice = 0; $choice -lt $routes.Count; $choice++) {
    $route = $routes[$choice]
    $capture = Join-Path $root "Builds/Issue42-Captures-v2/$route"
    $log = Join-Path $root "Logs/issue42-v2-capture-$route.log"
    Start-Process $playerV2 -WindowStyle Hidden -Wait -PassThru -ArgumentList "-commute-drive $choice -commute-limit 60 -commute-stall 55 -commute-density 0 -commute-time 10 -commute-method manual -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -force-d3d11 -commute-world-seed 197 -commute-city-blocks 13 -commute-captures `"$capture`" -logFile `"$log`""
}
& Logs/issue42-window-v2.ps1 -Player $playerV2 -LogName issue42-v2-postcapture
```

Use a fresh output directory for another player build. The headless results are in `Logs/issue42-{traffic,generated-world,regional-world,regional-layout,regional-movements,routing-3000,routing-5000}.log`. The v2 screenshots and review sheet are in `Builds/Issue42-Captures-v2`. The v1 screenshots are in `Builds/DriveValidation/<preference>-0-manual-10-limit60-stall55/` and their review sheet is `Logs/issue42-capture-review.png`. The v1 resolution checks used `-force-d3d11 -commute-repro-at 0 -commute-repro-hold`, with `-screen-width 2564 -screen-height 990 -screen-fullscreen 0` added for the wide check. The v1 size probes and output are `Logs/issue42-{default,wide}-window.ps1` and `.log`.

#### Tuning and human QA

The navigation HUD defaults to 27% of window width, with a saved 80–130% scale range. The local map starts at 750 m and auto-zooms to 2,050 m with speed. Local view defaults to heading up and the city view uses north up. Congestion thresholds are 1.22× and 1.65× free-flow time after scheduled signal delay is removed. The honest provider is the default. ETAs are travel seconds estimated from sampled lane pace, cycle-average signal delay and a two-second queue headway. Lane-change eligibility uses lane geometry and speeds. The driver still selects a safe live gap.

Offer settings on `CommuteGame` default to 15 s minimum savings, 30 s cooldown after closing, 12 s expiry and 5 s diversion lead. Cooldown and expiry use unscaled time. The itinerary can remain stable while the ETA changes, and preferences can share stretches of road. Recovery preserves the selected preference.

For owner QA, launch the Windows player normally. Use 1/2/3 or the GPS buttons to check each preference, and check the GPS at the wide size and at a smaller window. Press physical M and Escape to open and close the city map. While driving, use the mouse buttons on a faster-route card and exercise physical F7/F8 on separate offers. Verify that accepting updates the map and guidance, declining retains the current route, and the throttle stays responsive. Offers depend on traffic and require a feasible, timely divergence. Check F2 tuning, F3 traffic reporting, F4 diagnostics, F5 hold/resume, F6 NPC picking, Previous/Next junction, Backspace recovery and R restart. Visual checks of the live IMGUI card and mouse hit targets, physical standalone input, and full human commutes remain for owner QA before merge.

The next step is a fresh integration review of the shared branch using `Issue42-QA-v2`. Human QA and explicit merge approval remain pending.

### Independent integration gate at 723b21b

The independent review reproduced a planned Freeway lane change rerouting while the driver is following it, a provider-to-legacy-Director path that changes physical demand, and repeated recovery searches when the same unreachable lane flickers in and out at a fixed tick. It also found a City button/congestion legend overlap at 800 × 600 and 80% HUD scale. The route/ETA/offer fixtures and Windows evidence otherwise matched the plan. Hold the PR until these findings are corrected and reviewed sequentially, then rebuild into a new directory and rerun relevant validation.

#### Integration findings 1 and 3 (#39 / #38)

- Route revalidation keeps the planned lane change while the matched pose is following its diagonal, including when the matcher starts reporting the target lane. Guidance and the map show the remaining maneuver. ETA and offer lead use its remaining travel, and searches retain the in-progress movement as their first action. A car still centered in the source lane must have enough pavement for a fresh legal change.
- Failed recovery attempts are limited to one per lane per 10 traffic ticks across temporary match loss and alternating unreachable lanes. The first loss of a usable itinerary, a preference switch, and explicit placement can still search immediately. A failed active search skips the inactive preference searches because they use the same legal graph.
- Validation passed 54 Unity Edit Mode tests, including the seed 197 lane 514 → 515 change before lane 376, the matching straight-through miss, and same-tick unreachable lane flicker. The reviewer’s route probe followed 23,129 regional poses across all three preferences with zero route revision changes and observed zero repeated searches in ten same-tick reacquisitions of the unreachable lane. A partial-diagonal lead probe measured a 1.204 s drop over 30 m of progress. TrafficBench Release, generated and regional world checks, the regional layout audit, and all 53 regional movement checks passed. All six traffic hashes matched the #42 baseline.
- All 18 Unity Play Mode tests passed. Results and editor logs are in `Logs/integration-39-38-{edit,play}.{xml,log}`.

#### Integration finding 2 (#41)

- The gameplay tick and F3 event button call the same legacy Director entry point with the physical player lane. A demand shift follows the cheapest path to Work through baked legal lane connections using live `Traffic.Cost`. The search runs only after the event gates pass and the lane-pace intervention is ineligible. The target stays two lanes ahead when possible, with the existing seeded cadence, expiry and debug controls.
- Both focused Unity Edit Mode cases passed. At seed 671, honest and penalized reports selected different GPS routes while the scheduled tick-85 event and the forced event each produced the same boost target, expiry and signal delay across providers. The adapted headless reviewer probe matched interventions through tick 1,000 and confirmed forced demand at the regional spawn with automatic interventions disabled. TrafficBench Release compiled with zero warnings or errors, and the regional world check passed. Logs are in `Logs/integration-41-edit.{xml,log}` and `Logs/integration-41-headless.log`.
- Correct the remaining compact map overlap before the full suite and fresh Windows build.
