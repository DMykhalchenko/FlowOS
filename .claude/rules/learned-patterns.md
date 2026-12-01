# Learned patterns — what held more than once

Trace ID: TRC-PROC-LEARNED-RULES-001

The destination of the memory revision (`docs/process/memory-hygiene.md`): a finding confirmed MORE THAN ONCE — a second
session, incident or peer measurement — moves here from `MEMORY.md`; a one-off stays in memory until it recurs or goes stale.
Always loaded: **8 KB** cap (`core-guard.test.py`). Entry: what held, the evidence of EACH confirmation (date · who), the check. Extend a passage that already says it (`AGENTS.md` → *Evidence*); no host, address or
token; the owner promotes the best weekly (`docs/process/learned-rules-review.md`).

## Entries

### A view test does not reach the host's wiring: test the host, read the argument of the call, and give a clause its own test
- **Held:** twice in one review of #11674 (11-28, Brushka): the view test stayed green with `CanShare=`/`OnShare=` deleted from `EventDetail`; then `&& !_ownerLeaderOnly` could be removed with 541 of 541 green.
- **Check:** render the real host with the JS module faked (`JSInterop.SetupModule`), press the key and assert the ARGUMENT of the call (`…/s/{slug}/book/{id}`); a fixture needs the field the rule depends on (a slug), or it passes for the wrong reason. Mutate: delete the wiring, change the path, allow the draft, drop the clause: each red, then restored.
- 2026-11-28 · Brushka (found), Tesseract

### A background Bash call that detaches its own job completes at once
- **Held:** three times (2026-11-20 strict build + Architecture before two PRs; 2026-11-25 a dev server with a trailing `&`): the «completed (exit 0)» notice came seconds after launch while the build ran on.
- **Why / check:** `( … ) &` inside a `run_in_background` call ends the launcher, and the harness reports the launcher. Put the chain itself in the background call (no inner `&`); if it must detach, a second background call waits on a done-file and prints the results — a done-file still missing at the notice means the notice was the launcher's.
- 2026-11-20 … 11-25 · Tesseract, Brushka

### Before writing code, climb the reuse ladder; end the report with what you skipped; list the deferrals
- **Held:** NOT yet confirmed — adopted 2026-11-22 from an outside benchmark; drop at the 8-week review if no session shows it paying.
- **Ladder, first that fully works:** need at all → already in this codebase → platform/stdlib → an installed dependency → one line → the minimum code. Never lazy about callers, tests, validation, tenant checks, security.
- **End of every report:** what you skipped or did not check, next to what you did, never in place of a done item. A shortcut is `// shortcut: <limit>, <when to upgrade>`; `pwsh scripts/tooling/debt-ledger.ps1` lists them.
- 2026-11-22 · Brushka (ponytail review)

### A «nobody answered in N days» state is a stored status, a sweep that commits per row, and an event that closes the person's row
- **Held:** three times — `CollaborationRecommendation` (#6776), the contact ask (#11270) and the one-time contact offer (#11042 layer 8). A derived «expired» read would need the rule in every reader.
- **Shape / check:** append the status (`Expired`, string-stored, no migration); `IsDue(now)` / `Expire(now)` on the aggregate; a handler that reads `GetOpenDueAsync(now, batch)` and commits ONE ROW at a time through `TrySaveConcurrentlyAsync` (an answer mid-sweep is a lost race, not a failure); a `PeriodicWorker` with a heartbeat; an outbox handler that resolves the item `AsExpired`. Copy `ExpireCollaborationRecommendationsHandler`.
- **Prove it live:** act through the product, age one row in the LOCAL scratch database (`requested_at - interval '31 days'`), restart the stand; the worker's log line plus the row's new status are the evidence (twice, 11-23).
- 2026-11-23 · Tesseract

### A scratchpad path typed by hand drifts — `…-dmykhalchenko/FlowOS/…` for `…-dmykhalchenko-FlowOS/…` writes a stray directory
- **Held:** six times in two sessions, again 2026-11-25: the next call says «no such file», and the real file was never written.
- **Check:** set the directory once in the same command (`S=<the path the environment names>`) and `ls "$S/<file>"` before passing it to `--file`, `--body-file` or `Read`.
- 2026-11-23 · Tesseract

### A sweep window is wider than its tick, a dedup key makes the overlap safe, and a recipient is read from the handler, not the issue
- **Held:** twice for the window — the participants' reminders (#5624) and the leader reminder of #11364, exactly one tick wide, caught in review AFTER it merged. Once for recipients — five push keys listed under the wrong side in an issue; the handlers said otherwise.
- **Check:** a test of two sweeps further apart than the tick (17 min for 15) with the class between the windows — red with the one-tick window. For recipients: open the handler that requests the key and read `RecipientRef` / the resolver before writing the catalogue.
- 2026-11-24 · Tesseract (review), Brushka

### Test a script that talks to the browser through a pure model and an injected backend; prove it live by a script run before the page
- **Held:** twice on 2026-11-24 (#11319): `offline-snapshot.js` takes its store (`useBackend`) and clock (`useClock`), `offline.js` is a pure `buildModel(snapshot, now, lang)` plus a thin draw, so Jint runs the SHIPPED file under `ClientScripts` tests.
- **Check:** a mutation of the rule turns a named test red; the live probe sets `matchMedia('(display-mode: standalone)')` with `Page.addScriptToEvaluateOnNewDocument`, wipes IndexedDB first and reads it back with `C.evaluate(send, expr, { awaitPromise: true })`.
- 2026-11-24 · Brushka

### Compare a page with its board by TEXT before a screenshot, and read a screenshot's silence as «not in this frame»
- **Held:** twice on 2026-11-25 (#11381 audit): a first-screen shot lacked chips past the edge of a scroller and the table called them missing; board counters were called «stale» though `board-index.md` already said «без лічильників».
- **Check:** `curl` the page (Access headers read inside the command, never printed), strip tags, grep the board's lines (`git show <ref>:docs/ui/redesign/canvas/X.html`); read the index row and the decision it cites before calling a side wrong.
- 2026-11-25 · Brushka

### A code → text (or status) map is a table, tested row by row against independently recorded pairs
- **Held:** four times on 2026-11-25 (#11443: `HttpStatusFor` and the account, booking and operator error maps): a `switch` of rows scored complexity 56–244 and nothing said which row was missing.
- **Shape / check:** a dictionary in its own `internal` class; the test holds the recorded `code → key` pairs apart from the table, asserts each pair and the row COUNT, and that every key exists in the neutral AND the uk resource (`GetAllStrings(includeParentCultures: false)`). Red first: delete one row, point another at a missing key.
- 2026-11-25 · Tesseract

### A scope-per-operation client is tested as the real client over real handlers, with the stores as NSubstitute doubles
- **Held:** four times on 2026-11-25 (#11443: the waitlist, teachers, sign-up list and invitation clients).
- **Shape / check:** `new ServiceCollection()`, the substituted repositories as singletons and `AddScoped<TheHandler>()` by TYPE (the container resolves their constructors); aggregates from their real factories; dates far in the future (no clock read). Red first: remove one guard in the client and name the tests that fail.
- 2026-11-25 · Tesseract

### Check an issue's premise against live data BEFORE building its fix
- **Held:** twice on 2026-11-25: flowos-ops#3111 (the closing was not reproduced in two repro stacks) and #3168 («nothing re-runs an abandoned deploy» — the run table showed the same sha re-run 14 s and 2 min later).
- **Check:** read the table or log the issue is about (`flowos pipeline list --limit 200`, `pipeline status <id>`, `git log` of both repos for whose sha it is), name each row's outcome, build only what the rows leave open, and post the table on the issue.
- 2026-11-25 · Tesseract
