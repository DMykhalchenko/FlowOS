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
- **Held:** three times (2026-11-20 strict build + Architecture before two PRs; 2026-11-25 a dev server started with a trailing `&`): the «completed (exit 0)» notice came seconds after launch while the build ran on; reading it as the result would have meant opening a PR on an unmeasured build.
- **Why / check:** `( … ) &` inside a `run_in_background` call ends the launcher, and the harness reports the launcher. Put the chain itself in the background call (no inner `&`) so its exit is the result; if it must detach, a second background call waits on a done-file and prints the results. A done-file still missing when the notice arrives means the notice was the launcher's.
- 2026-11-20 … 11-25 · Tesseract, Brushka

### Before writing code, climb the reuse ladder; end the report with what you skipped; list the deferrals
- **Held:** NOT yet confirmed here — adopted 2026-11-22 from an outside benchmark (the `ponytail` agent skill: 39 tasks, -53% code, risky logic with a test 68% → 98%). Drop this entry at the 8-week review if no session of ours shows it paying; promote it if one does.
- **Ladder, first that fully works:** needs to exist at all → already in this codebase (helper, component, `IOutboxEventHandler`, a canon component) → platform/stdlib → an installed dependency → one line → the minimum code. Lazy about the solution, never about the change: callers, tests and fixtures it breaks are part of it, and validation, tenant checks and security are never cut.
- **End of every report:** one or two lines — what you skipped or did not check, and the risk the reader must know (next to the thing you did, as a limit, never in place of a done item: `AGENTS.md` → *A task is finished by its PR*).
- **A deliberate shortcut** is marked `// shortcut: <the limit>, <when to upgrade>`; a bug or debt found is `TODO … #N`. `pwsh scripts/tooling/debt-ledger.ps1` lists both and tags `no-ref` / `no-trigger` rows (`-Strict` exits 2); run it at a `/garden`.
- 2026-11-22 · Brushka (ponytail review)

### A «nobody answered in N days» state is a stored status, a sweep that commits per row, and an event that closes the person's row
- **Held:** three times — `CollaborationRecommendation` (#6776), the contact ask (#11270, D52-X7a) and the one-time contact offer (layer 8 of #11042, D52-X7c). A derived «expired» read would need the rule in every reader and a lazy transition on the next ask.
- **Shape / check:** append the status (`Expired`, string-stored, no migration); `IsDue(now)` and `Expire(now)` on the aggregate (the sweep asks, the aggregate does not expire itself); a handler that reads `GetOpenDueAsync(now, batch)` and commits ONE ROW at a time through `TrySaveConcurrentlyAsync` (the person answering mid-sweep is a lost race, not a failure); a `PeriodicWorker` with a heartbeat; an outbox handler that resolves the item `AsExpired`. Copy `ExpireCollaborationRecommendationsHandler`.
- 2026-11-23 · Tesseract

### Prove a time-driven sweep live by aging a row in the LOCAL scratch database and restarting the stand
- **Held:** twice (the ask's expiry, the offer's lapse; 2026-11-23). The worker ticks at start, so nothing needs to wait thirty days.
- **How / check:** do the action through the product first (a real click), `UPDATE … SET requested_at = requested_at - interval '31 days'` on the local dev database only (never staging or prod), kill the stand by its port's PID and start it again; the worker's own log line («expired 1 request(s)») plus the row's new status and the closed item are the evidence.
- 2026-11-23 · Tesseract

### A scratchpad path typed by hand drifts — `…-dmykhalchenko/FlowOS/…` for `…-dmykhalchenko-FlowOS/…` writes a stray directory
- **Held:** five times in one session (Write, `cat >`, a `--body-file`): the next call says «no such file» or the gate says «body file not found», and the real file was never written.
- **Check:** set the directory once in the same command (`S=<the path the environment names>`) and `ls "$S/<file>"` before passing it to `--file`, `--body-file` or `Read`.
- 2026-11-23 · Tesseract


### A sweep window is wider than its tick, a dedup key makes the overlap safe, and a recipient is read from the handler, not the issue
- **Held:** twice for the window — the participants' reminders (#5624) and the leader reminder of #11364, whose first version was exactly one tick wide and was caught in review AFTER it merged (a late tick leaves a gap, and nobody records that a reminder was owed). Once for recipients — the issue and a chat message listed five push keys under the wrong side (`booking.participant_cancelled`, `host_cancelled`, `class.cancelled_min_bookings`, `attendance.*_after_close`); the handlers said otherwise.
- **Check:** a test of two sweeps further apart than the tick (17 min for a 15 min tick) with the class between the windows — red with the one-tick window (mutate and run it). For a key's recipients: open the handler that requests it and read `RecipientRef` / the resolver before writing the catalogue.
- 2026-11-24 · Tesseract (review), Brushka

### Test a script that talks to the browser through a pure model and an injected backend; prove it live with a script run before the page and a read of IndexedDB
- **Held:** (a) the same shape twice on 2026-11-24 (#11319): `offline-snapshot.js` takes its store through `useBackend` and its clock through `useClock`, `offline.js` is a pure `buildModel(snapshot, now, lang)` plus a thin DOM draw, so Jint (no DOM, no IndexedDB) runs the SHIPPED file under `ClientScripts` tests; (b) four live runs: `Page.addScriptToEvaluateOnNewDocument` sets `matchMedia('(display-mode: standalone)')` before the page loads (an installed PWA), and `C.evaluate(send, expr, { awaitPromise: true })` reads the IndexedDB object store back, so «the row appeared» is checked against what was stored.
- **Check:** a mutation of the rule under test turns a named test red (for a static page, `OfflinePageTests`); the live probe wipes the database first (`indexedDB.deleteDatabase`), or the previous run's state answers for this one.
- 2026-11-24 · Brushka

### Compare a page with its board by TEXT before a screenshot, and read a screenshot's silence as «not in this frame»
- **Held:** twice on 2026-11-25 (#11381 audit): a first-screen shot lacked the chips «Онлайн» / «Є місця сьогодні» (past the edge of a horizontal scroller) and the table said they were missing; board counters were called «stale» when `board-index.md` already said «без лічильників».
- **How / check:** `curl` the page (Access headers read inside the command, never printed), strip tags, grep the board's lines (`git show <ref>:docs/ui/redesign/canvas/X.html`, strip tags); read the index row and the decision it cites before calling a side wrong. A correction is a comment on the issue.
- 2026-11-25 · Brushka
