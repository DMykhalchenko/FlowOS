# Learned patterns — what held more than once

Trace ID: TRC-PROC-LEARNED-RULES-001

The destination of the memory revision (`docs/process/memory-hygiene.md`, owner's rule of 150 lines,
2026-11-20): a finding that was confirmed MORE THAN ONCE — a second session, a second incident, a peer's
independent measurement — moves here from `MEMORY.md` and leaves memory. A one-off stays in memory until
it recurs or goes stale. Where `learned-gotchas.md` records a trap with its symptom, this records a pattern
that works, or a rule of thumb that the evidence has already carried twice.

Always loaded (no `paths:` scope), so it is capped like `learned-gotchas.md`: **8 KB**, enforced by
`core-guard.test.py`. Same entry contract: what held, the evidence of EACH confirmation (date · who), the
check that proves it. Extend a passage the core or `learned-gotchas.md` already has instead of adding a
fourth phrasing (`AGENTS.md` → *Evidence*); no host, address, chat id or token; the owner promotes the best
entries into the core at the weekly review (`docs/process/learned-rules-review.md`).

## Entries

### A background Bash call that detaches its own job completes at once
- **Held:** twice on 2026-11-20 (strict build + Architecture before two PRs): the «completed (exit 0)» notice came seconds after launch while the build ran on; reading it as the result would have meant opening a PR on an unmeasured build.
- **Why / check:** `( … ) &` inside a `run_in_background` call ends the launcher, and the harness reports the launcher. Put the chain itself in the background call (no inner `&`) so its exit is the result; if it must detach, a second background call waits on a done-file and prints the results. A done-file still missing when the notice arrives means the notice was the launcher's.
- 2026-11-20 · Tesseract

### Before writing code, climb the reuse ladder; end the report with what you skipped; list the deferrals
- **Held:** NOT yet confirmed here — adopted 2026-11-22 from an outside benchmark (the `ponytail` agent skill: 39 tasks, -53% code, risky logic with a test 68% → 98%). Drop this entry at the 8-week review if no session of ours shows it paying; promote it if one does.
- **Ladder, first that fully works:** needs to exist at all → already in this codebase (helper, component, `IOutboxEventHandler`, a canon component) → platform/stdlib → an installed dependency → one line → the minimum code. Lazy about the solution, never about the change: callers, tests and fixtures it breaks are part of it, and validation, tenant checks and security are never cut.
- **End of every report:** one or two lines — what you skipped or did not check, and the risk the reader must know (next to the thing you did, as a limit, never in place of a done item: `AGENTS.md` → *A task is finished by its PR*).
- **A deliberate shortcut** is marked `// shortcut: <the limit>, <when to upgrade>`; a bug or debt found is `TODO … #N`. `pwsh scripts/tooling/debt-ledger.ps1` lists both and tags `no-ref` / `no-trigger` rows (`-Strict` exits 2); run it at a `/garden`.
- 2026-11-22 · Brushka (ponytail review)
