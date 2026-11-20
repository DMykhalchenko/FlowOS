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
