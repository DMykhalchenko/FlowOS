# Definition of Done

Trace ID: TRC-PROC-DOD-001


A task is done only when:

- code builds
- tests pass, or reason for not running tests is stated
- test evidence is provided (commands run, results summarized) for non-trivial changes; coverage statement included when coverage tooling is active
- tenant boundaries are respected
- module boundaries are respected
- the module class diagram was read before the model was proposed, and named in `Diagrams reviewed:` on the issue and the PR — or that field says `N/A — no module boundary touched` (AGENTS.md → Architecture Rules; `flowos issue get <N>` injects the diagram)
- no unrelated refactoring is included
- documentation is updated when architecture or behavior changes
- security-sensitive behavior is not weakened

Documentation currency is mandatory:

- all affected docs must be updated in the same change, not postponed
- stale or contradictory documentation means the task is not done

Testing and quality-gate governance references:

- `docs/architecture/testing-strategy.md`
- `docs/process/quality-gates.md`
- `docs/process/developer-workflow.md`
