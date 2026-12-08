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
