---
paths:
  - "src/Web/**"
  - "docs/ui/**"
  - ".claude/skills/verify/**"
---

# Learned gotchas — UI work and live verification

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to the UI surface: loaded when a matching file is opened. Same entry contract as `learned-gotchas.md`.

## Entries

### A scratch request that «stopped being listed» was the evening tariff, not a regression
- **Symptom:** the host's «Шукають зал» block vanished after a rebuild though the probe fixture was unchanged (#12320 layer 4).
- **Cause / check:** the request (19:00, ceiling 400 ₴) is read against `RentalTerms.PriceOf`, and the demo hall's evening price is 600 ₴ from 18:00 — correct since the layer-3 pricing fix. Before debugging the page, set `max_hour_price_kopecks = null`: if the block returns, the fit rule is the answer. Also a fixed dock key matches `button` text (`/Надіслати/` with width > 0), not `.fpa-key`.
- 2026-12-07 · Tesseract

### A scratch row seeded `from <table> limit 1` takes ANOTHER tenant's id, and the probe reads the old state
- **Symptom:** the shop counter stayed «2 з 3» after a third product was inserted (#12216 layer 9).
- **Cause / check:** the demo seed holds other tenants' rows, so `select …, tenant_id, … from shop.products limit 1` copied a foreign tenant. Read the tenant from `"AspNetUsers".tenant_id` of the signed-in account and write it literally; after the insert `select tenant_id='<T>', name` to see which rows are the stand account's.
- 2026-12-06 · Tesseract

### A full-page `cdpshot` of a booking sheet repeats the sheet; a scratch SQL script through `podman exec` without `-i` runs nothing
- **Cause / check:** the sheet is fixed, so the stitched capture draws it once per viewport; for a sheet shoot the viewport after `scrollIntoView` of the action (`Page.captureScreenshot`, no `captureBeyondViewport`). `podman exec flowos_db_1 psql … <<'E'` reads no stdin without `-i` and prints nothing: read the row back after every scratch write.
- 2026-12-02 · Tesseract

### A live read of a staging URL behind Access: `secret-guard` refuses `sed`/`cat` of `~/.flowos/cf-access`, and a Node script is the sanctioned way
- **Symptom:** `ID=$(sed -n 1p ~/.flowos/cf-access)` → «would read or send … a credential or key file».
- **Cause / check:** the guard reads the command text. `verify/scripts/_cdp.js` exports `cfAccessCredentials()`; a script in the scratchpad that `require`s it and sends the two headers in Node never prints the token (used for the staging `.ics` of #11913: `fetch(base + path, { headers, redirect: 'manual' })`, print only the lines asked for). Never the override.
- 2026-12-01 · Tesseract

### A staging guest walk: «signed out» in a new process proves nothing, and a fixed button needs `el.click()`
- **Cause / check:** every `H.open` clears cookies, so read the session in the SAME process that booked; `clickSelector` drops `offsetParent === null` (a fixed confirm/dock button) — print the rect, use `el.click()` and say so. A `+999…` number plus `stand-session.ps1 -Phone` gives the code; a NEW number per walk (a repeat booking returned the empty form, #11911); ~10 sign-ins an hour gave `/error/429`. Delete throwaways via «Приватність → Видалити обліковий запис», never SQL.
- 2026-12-01 · Tesseract

### A scripted card sale and phone sign-up on a local stand stop silently in three places
- **Cause / check:** the card is refused unless the studio has Pro and its LiqPay key does not start `flowos_placeholder_`; a made-up pair works if the provider form is blocked and `/payments/callback` is POSTed, signed base64(sha1(key+data+key)). The phone field prefixes +380 on key typing: set `.value` whole. Smooth scroll never ends in headless Chrome: scroll `instant`.
- 2026-11-29 · Brushka

### A probe's sign-in fails «email/password not found inside the auth sheet» — the door is phone-first, and the tab keeps the last run's viewport
- **Cause / check:** the email form is behind «Продовжити з email» (1440) or «Інші способи» (phone); `H.open` signs in BEFORE it sets the viewport, so the door is drawn for whatever the tab still emulates (four failures in a row on 11-28, a 390 run included). `node .claude/skills/verify/scripts/chrome-up.js --force` resets the container; for 1440 open at 390, then `s.viewport(1440, 900, { mobile: false })`. At 390 a real click can miss while `el.click()` works — say so in the PR. Proof: the path after sign-in is not `/account/sign-in`.
- 2026-11-26 … 11-28 · Tesseract

### `board-gate` refusals: a whole Bash call, a worktree, a PR body that is not a file
- **Symptom / cause:** a `python3` script or a `grep` that only NAMES a `src/Web` file is refused whole and nothing runs (4× on 11-28): Read the board with the Read tool, then run the SAME script again, and keep such paths out of the command that edits. In a worktree the reads are recorded against the MAIN checkout's path: re-Read `<main checkout>/docs/ui/redesign/canvas/<Board>.html` and `board-index.md`; never fake a hook payload or use `FLOWOS_BOARD_GATE_OFF`.
- A board's SVG lines are ~20k tokens each: `Read` it with `limit: 4` (that registers it), take the text with a script (seen twice, 11-28).
- 2026-11-05 … 11-28 · Brushka, Tesseract

### A read in a Web client BEFORE a handler that locks and re-reads, in the SAME DI scope, hands the handler stale values
- **Symptom / cause:** `HostPaymentClient.RemindAsync` read the order to learn its payee, then the handler took its advisory lock and read again: EF returns the tracked instance unrefreshed, so the 24 h limit could be passed twice (#11704, found by `/code-review`; green tests, since they call the handler alone).
- **Check:** pre-read in its own `CreateAsyncScope`; the test gives each scope its own store and asserts `lock` before `read` (`TheRemindersUnitOfWork_ReadsTheOrderOnlyAfterItsLock`).
- 2026-11-29 · Brushka

### `stand-session.ps1` against a LOCAL stand answers 404: it reads the staging secret first
- **Cause / check:** it takes `~/.flowos/stand-secret` before `stand-secret-local`, so the server (started with `staging-flags.js --stand`) refuses the token. Run it with `HOME=<mktemp -d>` holding only a symlink `.flowos/stand-secret-local`; never `cat` either file (secret-guard).
- 2026-12-01 · Tesseract

### A layer that must not close its issue: `issue start` links the branch, and the link closes the issue on merge anyway
- **Symptom:** `flowos issue finish 11164` opened PR #11211 with `Related:` only, then `pr validate` said `LINKED_BUT_NOT_CLOSING`; auto-merge was already armed.
- **Cause / check:** for a non-last layer use `flowos pr open --issue N --relates --stack k/n --body-file …` (it unlinks first), not `issue finish`; if already open, `gh pr merge <N> --disable-auto`, close and reopen that way; `gh pr view <N> --json closingIssuesReferences` must be empty. Prose «does not close #N» reads as a closing verb (write «leaves the issue open»). An approved PR merges within minutes: read `flowos pr checks <N>` for a `MERGED` line before every push, carry the rest from a fresh `main`, and never rewrite a merged PR's body. A side-fix PR on a branch named `…-<issue>` closes that issue on merge too (#6274, 2026-12-01): name it without the number, or reopen at once.
- 2026-11-23 · Brushka

### A scratch payment inserted by SQL is invisible in «Оплати» unless it has an order whose payee is the studio
- **Cause / check:** `PaymentRepository.GetByTenantInWindowAsync` INNER JOINs `payments.orders` with `payee_kind = Studio AND payee_id = tenant_id`; a random `order_id` has no order, a cloned order keeps ITS payee (set `payee_id = tenant_id`). Read the repository query before inserting rows for a cell, pick amounts unique on screen, delete the scratch rows and orders after (local DB only).
- 2026-11-24 · Tesseract

### A «the step is gone» check passes when the step never opened — assert the open step in the same run
- **Symptom:** a staging probe printed `PASS … the step is gone` twice with 0 radio rows before and after: the pay key had not been found (#11046).
- **Cause / check:** an absence passes for every reason it can be absent: open the step with the real click, assert its rows are drawn (`radios >= 3`), then the absence, then what must be back. Chain a guarded push with `&&` to the end — a `;` pushes whatever is checked out.
- 2026-11-23 · Brushka

### A credential file's shape is not fixed, so a mask keyed on `:` or `=` prints it
- **Cause / check:** `sed -E 's/([:=]).*/\1 <masked>/' ~/.flowos/cf-access` printed the token in full (two raw lines, no separator; it needs rotating): the path was not in the guard's list (fixed in flowos-ops#3143). Never display such a file to see its shape: `wc -l` / `wc -c`, or read it into a variable inside the command that uses it.
- 2026-11-23 · Tesseract

### A capture that misses every selector at step 1 of every variant did not reach the page — read the URL first
- **Cause / check:** `HelpArticleCaptureTests` said «selector .bkl-shell is not on /b/<token>» for all 16 variants because the base URL carried a trailing `/` (`https://host//b/…`) or `staging=<url>` from `~/.flowos/stand-urls`. Strip both; `curl` the exact address the browser got (Access headers read inside the command) before theorising.
- 2026-11-23 · Tesseract

### Through the staging tunnel a redirecting route sends the browser to an absolute `https://127.0.0.1:18080` it cannot open
- **Check:** `curl -s -o /dev/null -w "%{redirect_url}" -H "Cookie: …" http://127.0.0.1:18080/<route>` names the final URL; open that in a host Chrome on its own CDP port, and send `stand-session.ps1` output (it prints the cookie) to a file.
- 2026-11-20 · Brushka

### A local dev server has the release flags OFF; staging has them ON
- **Cause / check:** a local server showed no rail at 1440 and a wrong claim reached a PR; `appsettings.Staging.json` → `Release` turns 25 flags on; before a 1440 / menu / calendar measurement flatten it into `Release__<Group>__<Key>=true` env vars (`.claude/skills/verify`, `staging-flags.js`) and say in the PR which flag state the numbers are from.
- 2026-11-11 · Brushka

### The over-settled («Переплата») sheet is not opened by `?item=`, and opening it writes audit rows
- **Cause / check:** `?item=` is honoured only by some cells; tag the row by its text and use a real click (`s.click`). Each open writes one `Order`-kind `compliance.contact_disclosures` row and a worker adds a `notifications.action_items` row: after the pass `select count(*) … where subject_id=<order>` on both must be 0.
- 2026-11-20 · Tesseract

### A probe that clicks the first element matching a dock key's label hits a hidden 0×0 copy
- **Cause / check:** the label exists twice — a hidden `.ar-key.ar-dock` (rect 0×0) and the visible `.fpa-key`. Select by `getBoundingClientRect().width > 0`; the browser container reaches the dev server as `http://host.containers.internal:5000`.
- 2026-11-23 · Tesseract

### The shared local database holds rows encrypted with lost DataProtection keys, so every demo seed fails there
- **Cause / check:** `/embed/s/demo-stand` answers «Сервіс тимчасово недоступний», the log says `Seed scenario … failed`, `key {…} was not found in the key ring`: the ring is `.flowos/dp-keys` in the checkout (a worktree has none) while the DB keeps rows from an older one (`grep -c "Seed scenario.*failed" .tmp/devserver.log`). Use a scratch database (`ConnectionStrings__Platform` / `__Integrations`); never reset the shared one.
- 2026-11-26 · Brushka

### `Blazor.navigateTo` between routes of different analytics kinds is a full load, so an «in-circuit» probe measures a prerender
- **Cause / check:** `AnalyticsBoundary` forces a document load when the kind changes (marketing / app / none) and between two marketing pages (#11604). Start from the same kind (`/account/sign-in` → `/invite/…`) and assert a `window` marker survived.
- 2026-11-28 · Brushka

### `board-authoring.md` §4 renders with Playwright, which does not launch on this host — headless Chrome renders a board
- **Cause / check:** `google-chrome --headless=new --window-size=500,844 --force-device-scale-factor=2 --virtual-time-budget=4000 --screenshot=<png> file://<board>` (a fresh `--user-data-dir` in the scratchpad), then crop to 780×1688 with PIL (the window cannot be 390 wide, the board is). `cdpshot.js` refuses a board (no viewport meta).
- 2026-11-28 · Brushka
