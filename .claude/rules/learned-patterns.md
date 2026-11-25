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
- **Held:** NOT yet confirmed — adopted 2026-11-22 from an outside benchmark (`ponytail`). Drop at the 8-week review if no session of ours shows it paying; promote if one does.
- **Ladder, first that fully works:** need at all → already in this codebase (helper, component, `IOutboxEventHandler`) → platform/stdlib → an installed dependency → one line → the minimum code. Never lazy about callers, tests, validation, tenant checks, security.
- **End of every report:** what you skipped or did not check, next to the thing you did, never in place of a done item (`AGENTS.md` → *A task is finished by its PR*). A shortcut is `// shortcut: <limit>, <when to upgrade>`; debt found is `TODO … #N`; `pwsh scripts/tooling/debt-ledger.ps1` lists both.
- 2026-11-22 · Brushka (ponytail review)

### A «nobody answered in N days» state is a stored status, a sweep that commits per row, and an event that closes the person's row
- **Held:** three times — `CollaborationRecommendation` (#6776), the contact ask (#11270) and the one-time contact offer (#11042 layer 8). A derived «expired» read would need the rule in every reader.
- **Shape / check:** append the status (`Expired`, string-stored, no migration); `IsDue(now)` / `Expire(now)` on the aggregate; a handler that reads `GetOpenDueAsync(now, batch)` and commits ONE ROW at a time through `TrySaveConcurrentlyAsync` (an answer mid-sweep is a lost race, not a failure); a `PeriodicWorker` with a heartbeat; an outbox handler that resolves the item `AsExpired`. Copy `ExpireCollaborationRecommendationsHandler`.
- 2026-11-23 · Tesseract

### Prove a time-driven sweep live by aging a row in the LOCAL scratch database and restarting the stand
- **Held:** twice (the ask's expiry, the offer's lapse; 2026-11-23).
- **Check:** do the action through the product first (a real click), `UPDATE … SET requested_at = requested_at - interval '31 days'` on the local dev database only, restart the stand; the worker's log line («expired 1 request(s)») plus the row's new status and the closed item are the evidence.
- 2026-11-23 · Tesseract

### A scratchpad path typed by hand drifts — `…-dmykhalchenko/FlowOS/…` for `…-dmykhalchenko-FlowOS/…` writes a stray directory
- **Held:** six times in two sessions (Write, `cat >`, a `--body-file`; again 2026-11-25): the next call says «no such file» or the gate says «body file not found», and the real file was never written.
- **Check:** set the directory once in the same command (`S=<the path the environment names>`) and `ls "$S/<file>"` before passing it to `--file`, `--body-file` or `Read`.
- 2026-11-23 · Tesseract

### A sweep window is wider than its tick, a dedup key makes the overlap safe, and a recipient is read from the handler, not the issue
- **Held:** twice for the window — the participants' reminders (#5624) and the leader reminder of #11364, exactly one tick wide, caught in review AFTER it merged (a late tick leaves a gap nobody records). Once for recipients — five push keys listed under the wrong side in an issue and a chat message; the handlers said otherwise.
- **Check:** a test of two sweeps further apart than the tick (17 min for 15) with the class between the windows — red with the one-tick window. For recipients: open the handler that requests the key and read `RecipientRef` / the resolver before writing the catalogue.
- 2026-11-24 · Tesseract (review), Brushka

### Test a script that talks to the browser through a pure model and an injected backend; prove it live with a script run before the page and a read of IndexedDB
- **Held:** the same shape twice on 2026-11-24 (#11319): `offline-snapshot.js` takes its store (`useBackend`) and clock (`useClock`), `offline.js` is a pure `buildModel(snapshot, now, lang)` plus a thin draw, so Jint runs the SHIPPED file under `ClientScripts` tests; four live runs set `matchMedia('(display-mode: standalone)')` with `Page.addScriptToEvaluateOnNewDocument` and read IndexedDB back with `C.evaluate(send, expr, { awaitPromise: true })`.
- **Check:** a mutation of the rule turns a named test red; the live probe wipes the database first (`indexedDB.deleteDatabase`).
- 2026-11-24 · Brushka

### Compare a page with its board by TEXT before a screenshot, and read a screenshot's silence as «not in this frame»
- **Held:** twice on 2026-11-25 (#11381 audit): a first-screen shot lacked chips past the edge of a horizontal scroller and the table said they were missing; board counters were called «stale» when `board-index.md` already said «без лічильників».
- **Check:** `curl` the page (Access headers read inside the command, never printed), strip tags, grep the board's lines (`git show <ref>:docs/ui/redesign/canvas/X.html`); read the index row and the decision it cites before calling a side wrong.
- 2026-11-25 · Brushka

### A code → text (or status) map is a table, tested row by row against independently recorded pairs
- **Held:** four times on 2026-11-25 (#11443: `HttpStatusFor` and the account, booking and operator error maps): a `switch` of rows scored complexity 56–244 and nothing said which row was missing.
- **Shape / check:** the map is a dictionary in its own `internal` class; the test holds the recorded `code → key` pairs written out apart from the table, asserts each pair and the row COUNT, and that every key exists in the neutral AND the uk resource (`GetAllStrings(includeParentCultures: false)`; a fallback hides a missing uk key). Red first: delete one row and point another at a missing key.
- 2026-11-25 · Tesseract

### A scope-per-operation client is tested as the real client over real handlers, with the stores as NSubstitute doubles
- **Held:** four times on 2026-11-25 (#11443: the waitlist, teachers, sign-up list and invitation clients).
- **Shape / check:** `new ServiceCollection()`, the substituted repositories as singletons and `AddScoped<TheHandler>()` by TYPE (the container resolves their constructors); aggregates from their real factories; dates far in the future (no clock read). Red first: remove one guard in the client and name the tests that fail.
- 2026-11-25 · Tesseract
