---
paths:
  - "src/Web/**"
  - "docs/ui/**"
  - ".claude/skills/verify/**"
---

# Learned gotchas — UI work and live verification

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to the UI surface on purpose: loaded when a matching file is opened, not in every session. Same entry
contract and same rules as `learned-gotchas.md` (symptom, cause, the check that proves it, date, who found
it; no duplicate of the core; no host, address or token).

## Entries

### A probe's sign-in fails «email/password not found inside the auth sheet» — the door is phone-first, and every `H.open` starts a fresh session
- **Cause / check:** the email form is behind «Продовжити з email» (1440) or «Інші способи» then the email option (phone); each script signs in itself (`setValue('input[name="Email"]' / '"Password"')`, the form's last submit). At 390 a real click can miss while `el.click()` works — say so in the PR. Proof: the path after sign-in is not `/account/sign-in`.
- 2026-11-26 · Tesseract

### A scratch payment inserted by SQL is invisible in «Оплати» unless it has an order whose payee is the studio
- **Symptom:** six `payments.payments` rows in the signed-in studio's tenant, signed in as its host with the Host facet, and the cell said «Немає платежів, що очікують підтвердження» (3 reloads, a longer settle, a deep link `?item=`); the first `.fmd-master` row list had no payment at all.
- **Cause / check:** `PaymentRepository.GetByTenantInWindowAsync` INNER JOINs `payments.orders` on `order_id` with `order.payee_kind = Studio AND order.payee_id = tenant_id`. A random `order_id` has no order; a clone of an existing order keeps ITS payee (not the tenant), so set `payee_id = tenant_id` on the clone. Read the repository query before inserting rows for a cell, and pick amounts unique among the rows on screen (a second 500 ₴ row took the click). Delete the scratch rows and their orders when done; the DB is the local one only.
- 2026-11-24 · Tesseract

### A «the step is gone» check passes when the step never opened — assert the open step in the same run, and chain a guarded push with `&&`
- **Symptom:** a staging probe of «× and Esc return from the pay choice to the class» printed `PASS … the step is gone` twice, with 0 radio rows before and after: the pay key had not been found, so no step had opened (#11046; the same probe on the real key failed both, and ✕ closed the whole panel). Separately, `sed … && git add … && git commit …; git push` ran the push after the `sed` failed.
- **Cause / check:** an absence passes for every reason it can be absent. Open the step with the real click and assert its rows are drawn (`radios >= 3`) in the same run, then the absence, then the thing that must be back; a control that passes on a panel never stepped into says whether the key can close anything. Chain with `&&` to the end, or the `;` pushes whatever is checked out.
- 2026-11-23 · Brushka

### A credential file's shape is not fixed, so a mask keyed on `:` or `=` prints it
- **Symptom:** `sed -E 's/([:=]).*/\1 <masked>/' ~/.flowos/cf-access` printed the Cloudflare Access service token in full; the file is two raw lines (id, then secret) with no separator, and the token is now in the transcript (it needs rotating).
- **Cause / check:** `scripts/tooling/stand-session.ps1` documents two shapes (raw lines or `Name=value`), and the secret-guard stops `grep`/`cat` of a credential path but not a `sed` that names it. Never display such a file to see its shape: `wc -l` and `awk '{print length}'`, or read each line into a variable inside the command that uses it and print nothing.
- 2026-11-23 · Tesseract

### A capture that misses every selector at step 1 of every variant did not reach the page — read the URL before the markup
- **Symptom:** `HelpArticleCaptureTests` said «selector .bkl-shell is not on /b/<token>» for all 16 variants, twice; the same link answered the right page to `curl`. The first time it was read as a product defect and explained with a plausible but unrelated cause.
- **Cause / check:** the test opens `{FLOWOS_E2E_BASE_URL}{path}`, and the base URL carried a trailing `/` (`https://host//b/…`); `~/.flowos/stand-urls` can also hold `staging=<url>`. Strip both (`URL="${URL%/}"`, `sed 's/^staging=//'`). When everything misses, `curl` the exact address the browser got, with the Access headers read inside the command, and compare before theorising.
- 2026-11-23 · Tesseract

### A layer that must not close its issue: `issue finish` links the branch, and the link closes the issue on merge anyway
- **Symptom:** `flowos issue finish 11164 --body-file …` opened PR #11211 with `Related:` only, then `pr validate` said `LINKED_BUT_NOT_CLOSING` (the branch is linked to the issue by `issue start`); auto-merge was already armed.
- **Cause / check:** `issue start` links the branch to the issue (Development panel), so GitHub lists it as a closing reference whatever the body says. For a non-last layer use `flowos pr open --issue N --relates --stack k/n --body-file …` (it unlinks first) and not `issue finish`; if the PR is already open, `gh pr merge <N> --disable-auto`, close it and reopen that way. Check: `gh pr view <N> --json closingIssuesReferences` is empty.
- **Also:** prose «does not close #N» is read as a closing verb (`RELATED_BUT_CLOSING`; write «leaves the issue open», `docs/process/git-and-pr-flow-gotchas.md`). An approved PR is merged by the owner within minutes: read `flowos pr checks <N>` for a `MERGED` line before every push to a layer branch, carry the rest from a fresh `main`, and never rewrite a merged PR's body to describe what did not merge (a correction names what merged and links the PR that carries the rest).
- **Same session, a Bash call that only names a `src/Web/**` page** (a `grep … FeedPage.razor` next to a test edit) is refused whole by `board-gate`, and nothing in it runs: keep such paths out of the command that edits.
- 2026-11-23 · Brushka

### `board-gate` refuses `src/Web` edits after a Read of the board from a worktree
- **Symptom:** a session in a worktree Read the boards and `board-gate` kept refusing; no state file appeared in `$TMPDIR/flowos-board-gate/`.
- **Cause / check:** reads are recorded against the MAIN checkout's absolute path. Re-Read `<main checkout>/docs/ui/redesign/canvas/<Board>.html` and `board-index.md` with the Read tool; the state file then appears. Never fake a hook payload or use `FLOWOS_BOARD_GATE_OFF` to get around it.
- 2026-11-05 · Brushka

### `flowos pr open` / `issue finish` on a UI diff is refused when the body is not a file
- **Symptom:** `board-gate: this PR touches src/Web UI files and its body cannot be read from the command. Pass --body-file <file>` (2× in one session).
- **Cause / check:** the gate must read the `Board:` and `Table: #8226 · …` lines and cannot see an inline body or a `$(…)`/heredoc one. Write the body to a file in an EARLIER call, then `--body-file <literal path>` — a `$VAR` in the path is not expanded by the gate and reads as «file not found»; a retry must change the form, not retype the command.
- 2026-11-21 · retro-improver proposal, 2× in one session
- **Same trap, edit form (3× on 2026-11-22):** a `sed` on the body in the SAME call as `pr open` never runs — the gate refuses first, and the next try reads the unchanged file. Edit the body in its own call. `Board: N/A - <reason>` needs 3+ non-space characters right after the dash (`N/A - no pixel…` fails with «needs a reason»; `N/A - pixel-free, …` passes).
- 2026-11-22 · Brushka

### Through the staging tunnel a route that redirects sends the browser to an absolute `https://127.0.0.1:18080` it cannot open
- **Symptom:** `ERR_SSL_PROTOCOL_ERROR` on `/admin/crm/{id}`; `stand-session.ps1` also prints the session cookie.
- **Cause / check:** `curl -s -o /dev/null -w "%{redirect_url}" -H "Cookie: …" http://127.0.0.1:18080/<route>` names the final URL (`/me/feed?group=clients&client=…`); open that directly in a host Chrome on its own CDP port, and send the script's output to a file, not the terminal.
- 2026-11-20 · Brushka

### A local dev server has the release flags OFF; staging has them ON
- **Symptom:** at 1440 px a local server showed no rail and a centred column; staging shows a rail and a body to the right edge. A wrong claim («the shell has no rail») reached a PR and a peer's re-measurement overturned a defect.
- **Cause / check:** `appsettings.Staging.json` → `Release` turns 25 flags on (`Shell.DesktopRail`, `Shell.MenuBoard`, `Calendar.PhoneBoards`, …); a plain `dotnet run` has them off. Before a 1440 / menu / calendar measurement, flatten `Release` of that file into `Release__<Group>__<Key>=true` env vars (skip `//` keys and `false` ones) and start the server with them (`.claude/skills/verify`, `staging-flags.js`); say in the PR which flag state the numbers are from.
- 2026-11-11 · Brushka

### The over-settled («Переплата») sheet is not opened by `?item=`, and opening it writes audit rows
- **Symptom:** `/me/feed?group=payments&item=<order id>` listed the credit row but opened no sheet; after the live pass `compliance.contact_disclosures` and `notifications.action_items` held rows for the scratch order that deleting the order and its payments did not remove.
- **Cause / check:** `?item=` is honoured only by some cells; for a credit, tag the row by its text (`Переплата` + the class) and use a real click (`_harness.js` `s.click`). Each open of the sheet writes one `Order`-kind disclosure row, and a worker adds an action item: after the pass `select count(*) from compliance.contact_disclosures where subject_id=<order>` and the same on `notifications.action_items.subject_id` must be 0.
- 2026-11-20 · Tesseract

### A probe that clicks the first element matching a dock key's label hits a hidden 0×0 copy
- **Symptom:** a real click on «Попросити контакти» changed nothing and no handler ran (no log, no row); the key was drawn and `find` matched it.
- **Cause / check:** the label exists twice — a hidden `.ar-key.ar-dock` inside `.dock-wrap` (rect 0×0) and the visible `.fpa-key`. Select by `getBoundingClientRect().width > 0` or by `.fpa-key`, and print the rect of what you are about to click; the browser container reaches the dev server as `http://host.containers.internal:5000`, not `localhost`.
- 2026-11-23 · Tesseract


### The shared local database holds rows encrypted with lost DataProtection keys, so every demo seed fails there
- **Symptom:** a local server's `/embed/s/demo-stand` answered «Сервіс тимчасово недоступний» (the page swallows the exception); the log said `Seed scenario … failed` with `CryptographicException: key {…} was not found in the key ring`.
- **Cause / check:** the dev key ring is `.flowos/dp-keys` inside the checkout, and a worktree starts with none, while the DB `flowos` keeps rows made under an older ring. `grep -c "Seed scenario.*failed" .tmp/devserver.log` is non-zero. Create a scratch database (`CREATE DATABASE flowos_verify…`) and start the server with `ConnectionStrings__Platform` / `__Integrations` pointing at it: seeds ran clean (0 failures). Never reset the shared one.
- 2026-11-26 · Brushka

### `Blazor.navigateTo` between routes of different analytics kinds is a full load, so an «in-circuit» probe measures a prerender
- **Symptom:** a `window` marker set before `navigateTo` was gone after it on four route pairs, with the circuit connected (#11604).
- **Cause / check:** `AnalyticsBoundary` forces a document load when the kind changes (marketing / app / none) and between two marketing pages. Start from the same kind (`/account/sign-in` → `/invite/…`, `/help` → `/gift/…`) and assert the marker survived, or the check is about the server render.
- 2026-11-28 · Brushka
