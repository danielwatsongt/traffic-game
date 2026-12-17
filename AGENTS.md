# AGENTS.md

## Epic Execution Protocol

When assigned a parent issue:

### Planning phase
- Retrieve the parent issue and all descendant issues, including acceptance criteria, comments, and dependencies.
- Inspect the existing codebase and identify architectural constraints.
- Produce a comprehensive implementation plan covering all issues.
- Identify execution order, architectural decisions, testing strategy, and risks.
- Obtain human approval before implementation.

### Execution phase
- Prefer inexpensive, reversible experiments over speculative debate. Within an approved objective, proactively test plausible solutions without requesting additional approval. Measure the outcome, retain improvements, and discard unsuccessful experiments. Failed experiments are acceptable. Unvalidated changes are not.
- Create a single feature branch for the epic.
- Persist the approved plan and execution progress in a repository document so work can resume across sessions.
- Implement all child issues in dependency order.
- Validate each issue against its acceptance criteria.
- Run relevant automated tests and resolve failures.
- Create logical commits referencing the corresponding issue numbers.
- Update GitHub issue progress.
- Continue automatically without requesting approval between issues.
- Make reasonable implementation decisions independently and document them.

### Escalation policy
Only interrupt the human when:
- A material product requirement is ambiguous.
- A significant departure from the approved architecture is necessary.
- A blocker cannot be resolved independently.
- An action requires credentials, additional permissions, or destructive changes.

### Completion phase
- Run the full relevant test suite.
- Verify integration across all child issues.
- Create a pull request referencing the epic and completed child issues.
- Report implementation results, test coverage, known limitations, and manual validation instructions.
- Do not merge without human approval.

### Local Windows build handoff

- As soon as a playable build is available, notify the owner and give them the
  executable path. Enable human QA while automated validation is still running.
- Preserve the build handed to the owner while development and testing continue.
  Put subsequent builds in a separate directory.
- After the PR is merged, delete superseded builds for that PR and retain the
  latest verified build. Preserve previous sprint regression fixtures.
- Prefer a 2564 x 990 game window for builds handed to the user when feasible.
- Keep QA and benchmark launch settings consistent with their comparison runs.
- Point the user to the latest executable in its build directory. Create a ZIP only when requested.

## Session execution reporting

- Maintain a concise, durable execution report in the repository for every
  development session, including partial sessions and handoffs. For epic work,
  append session entries to the existing epic execution record; otherwise use
  a dedicated report under docs. Update at meaningful checkpoints so an
  interrupted session does not lose all progress.
- Record session identifier, date, project/branch, issue references, model
  identifier, reasoning effort (including persistent mode if applicable),
  and Codex CLI version when available. Record model or effort changes.
- Record elapsed wall-clock time and input, cached input, output, reasoning
  and total tokens where available, with units and source. Record five-hour
  and weekly usage-limit snapshots and resets when available; distinguish
  account-wide snapshots from session-specific consumption.
- Prefer actual runtime metadata or read-only local session-log extraction.
  Extract only necessary metadata, not conversation transcripts, credentials,
  or unrelated project data. Do not commit raw session logs or secrets.
  Mark unavailable metrics as unavailable; never invent or estimate them
  without clearly labeling the estimate.
- Avoid double-counting cumulative token counters, cached input (a subset of
  input), or reasoning tokens included in output. Distinguish cumulative
  snapshots from incremental usage. For resumed sessions, record only new
  consumption when it can be determined reliably.
- Summarize work completed, commits, tests run and results, relevant benchmark
  measurements, build paths, outstanding issues, blockers, and next steps.
  Distinguish verified results from pending human QA.
- At epic completion, aggregate non-overlapping session metrics in the
  execution report and summarize them in the PR. Keep reporting lightweight
  and do not delay implementation or fabricate final metrics that are not
  yet observable.
