# Usage baseline execution report

December 15, 2026 | Be There in Five | `docs/codex-usage-baseline` | #66

Pulled main at ab5d3e1 and committed the [usage baseline](codex-usage-baseline.md) in f319407. Verified all nonzero token increments against last-request counters and checked the baseline diff for whitespace errors. No blockers. Documentation only, so Unity tests, builds, benchmarks and manual QA are inapplicable. Next step at this checkpoint is PR submission and merge.

## Session checkpoint

- Local Codex session `01a27a82-88c7-7ca1-9e1b-cd8c86bbe4f9`, CLI 0.176.0, model `gpt-6.3-astra`. No model change. Effort and persistent mode unavailable.
- From 16:21:44 to 16:27:32 UTC, about 5 min 48 s elapsed. Local session-log cumulative counters at this checkpoint show 383,035 input (364,954 cached) and 4,517 output (34 reasoning), totaling 387,552 tokens. This overlaps the baseline audit and must not be added to it.
- Account usage at the checkpoint was 3% for five hours (reset Dec 15 at 21:21:48 UTC) and 0% weekly (reset Dec 22 at 16:21:48 UTC). Final session metrics were unavailable at commit time.
