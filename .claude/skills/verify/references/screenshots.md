# Screenshots — reusable script (raw CDP — canonical)

**Use [`cdpshot.js`](cdpshot.js)** — a raw Chrome DevTools Protocol shooter (no Playwright). The bundled `playwright-core` can't launch the system Chromium — `ERR_ASSERTION` in `processLauncher`, zero PNGs — so `cdpshot.js` connects to a `--remote-debugging-port` over a `ws` connection + `Page.captureScreenshot`. Version-independent; it also logs in and attempts the disciplines gate.

```bash
# 1) browser: start the container per "Prerequisites" above (CDP on 9222) and seed a page target:
podman run -d --rm --name flowos-cdp -p 127.0.0.1:9222:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell
curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank" >/dev/null
# 2) shoot (logs in, passes the disciplines gate best-effort, mobile viewport):
node .claude/skills/verify/scripts/cdpshot.js 9222 http://host.containers.internal:5000 <email> '<password>' .tmp 390x844 /me/feed /calendar
#   → .tmp/live-<route>.png  (send with SendUserFile). Re-run the PUT to re-seed a target between shots.
# 3) put the evidence on the PR — one "Screenshots" comment, edited in place (flowos-ops#2270):
flowos pr attach <N> .tmp/<viewport>/live-me-feed.png --caption "390px dark"
```

`pr attach` takes PNG/JPEG/GIF/WebP (judged by content), up to 10 files / 2 MB each / 3 MB a call, and
reads the files on **your** host and sends the bytes — so it works from any machine. Attach per
viewport/theme (the caption is the label; `cdpshot.js` filenames omit the viewport). The images live on
a private flowos-ops branch: do not attach a shot of production data.

> Verified E2E for #2396: this exact path (container on 9222 + PUT-seeded target + unchanged `cdpshot.js`)
> logged in as `s2.student@demo.flowos.ua` and captured the gated `/me/feed` at 390px and 1440px against a
> live `dotnet run` dev server — real feed data, no host browser binary.

Login goes through the **email row**, not the phone field: DEC-121 made `/account/sign-in` ONE phone field
(`input[name="PhoneNumber"]`), and since DEC-156 the other ways in are rows under it (`.auth-ways`), the
email row being `.auth-ways [data-way="email"]`. Clicking it opens the sheet, whose fields are
`.auth-sheet #af-email input[name="Email"]`/`[name="Password"]`. The click is a REAL CDP mouse
event; a synthetic `el.click()` is ignored by the Blazor Server handlers. `fillAndSubmitLogin`
does all of this, waits for the door to actually clear, and **throws** if it does not — see gate 6.

**Seed profiles / accounts:**
- Empty (default): `dev-owner@flowos.local` / `DevOwner!2026` — Host, **no tenant**; `/admin/*` and most `/practitioner/*` gate out, `/me/*` reachable.
- Populated: restart the dev server with `FLOWOS_SEED_PROFILE=demo` for demo studios/teachers/schedules. Accounts: `sN.student@demo.flowos.ua` / `sN.teacher@demo.flowos.ua`; `s6.teacher@demo.flowos.ua` / `Demo!S6#2026`; studios `Demo!Studio#2026`.
- **The trust surfaces** (#2599): the S5 scenario conducts and SEALS one class that ended an hour ago — host + teacher + both students present. So `s5.student1@demo.flowos.ua` / `s5.student2@demo.flowos.ua` (`Demo!S5#2026`) each have a **real reflection form** at `/me/reflection/{OccurrenceId}` for the 24h after the seed ran, with two live edges (teacher · space). Get the id from the DB: `select id from attendance.act_occurrences where status = 1;`. Nothing in the app links to that route yet (#2601) — navigate to it directly. Before this, `attendance.act_occurrences` was empty and neither trust surface existed for anyone exploring the demo.

> **Disciplines hard-gate.** Every account with `disciplines.Count == 0` lands in the disciplines onboarding gate (`ShellGateState.HardGateActive`), so `/me/feed` etc. redirect to it. `cdpshot.js` attempts to pass it (real CDP `Input.dispatchMouseEvent` on two rows + Save, selected by structure — `.disc-gate .dms-rows .dms-row input[type="checkbox"]`/`.dk-act--save`, not discipline-name text, so it survives localization and discipline-list changes — #4347: was `.disc-gate .chips .chip`, FlowOS#4104's DisciplineMultiSelect replaced the chip grid this used to target), and now **verifies `.disc-gate` is actually gone afterward** — if the gate-pass fails, it prints a loud `WARNING` instead of silently screenshotting the still-gated page. **Prefer a pre-seeded demo account over relying on the gate-pass** for real populated-page shots: `FLOWOS_SEED_PROFILE=demo` accounts (below) already have disciplines set and skip the gate entirely — deterministic, no synthetic-click dependency at all. The old Playwright [`screenshot.js`](screenshot.js) is retained only as a historical reference — it does not run on this host.

# Sweep every page — `shot-all.js` (contact sheet)

**Use [`shot-all.js`](shot-all.js)** to screenshot many routes at once and get a single self-contained HTML **contact sheet** (thumbnail grid, data-URI images — one shareable file). It reuses `cdpshot.js`'s raw-CDP login + disciplines-gate pass, and logs in **once per account** (clearing cookies between accounts via `Network.clearBrowserCookies`).

```bash
# 1) browser: the same container as cdpshot (CDP on 9222) + a seeded page target:
podman run -d --rm --name flowos-cdp -p 127.0.0.1:9222:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell
curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank" >/dev/null
# 2) sweep (built-in manifest = public + student + host routes × mobile/desktop):
node .claude/skills/verify/scripts/shot-all.js 9222 http://host.containers.internal:5000 .tmp/contact
#   → .tmp/contact/<account>-<route>-<vp>.png  +  .tmp/contact/contact-sheet.html
```

Pass a JSON manifest as a 4th arg to override the routes/accounts/viewports:
`node scripts/shot-all.js 9224 <base> .tmp/contact manifest.json` — shape `{ accounts, viewports, routes:[{path,account,label}] }`. Accounts default to the demo-seed logins (`s2.student` / `s7.host`, passwords `Demo!S{N}#2026`); `account:"public"` skips login.

> **Admin routes now sweep cleanly (#3115) — and the caveat that used to sit here was wrong about why.** It read: *"`s7.host` lands on the admin/studio disciplines hard-gate, so `/admin/*` shots capture the gate, not the page (synthetic clicks don't stick on Blazor Server). Seed that account's disciplines first."* The blame was misplaced. Clicking was never the problem: the admin gate reads **tenant-level** `place_characteristics`, no demo scenario wrote that row, and **no demo host could open a single `/admin/*` route**. No amount of clicking satisfies a fixture that does not exist — so every host contact sheet taken from the demo profile was photographing the gate, while this note explained the symptom away as a shooter quirk. #3115 seeds the row; `s7.host` and `s2.student` both sweep cleanly now.
>
> Two things worth keeping from that mistake. **A caveat that explains a failure plausibly stops anyone looking for the real cause** — this one held for a year and made the tooling look like the culprit. And `cdpshot.js`'s gate-pass targets `.disc-gate .dms-rows .dms-row input[type="checkbox"]`, which is the **student** onboarding gate; the admin gate is the settings drum at `/admin/settings/disciplines` and those selectors never matched it. The gate-pass was silently a no-op for every host account, which is exactly the shape the shooter's own `WARNING` check exists to prevent.
