# Screenshots — `cdpshot.js`, the one entry point (raw CDP)

**`scripts/cdpshot.js`** is the only screenshot script (#10046; `screenshot.js`, `shoot-matrix.js`, `shot-all.js`
and `cropshot.js` were folded into it). Raw Chrome DevTools Protocol over [`_harness.js`](../scripts/_harness.js) — no
Playwright: the bundled `playwright-core` cannot launch the system Chromium (`ERR_ASSERTION` in `processLauncher`,
zero PNGs), and the Chrome DevTools MCP has no network access (SKILL.md).

```bash
# 1) browser: the container per browser-containers.md (CDP on 9222) and a seeded page target
podman run -d --rm --name flowos-cdp -p 127.0.0.1:9222:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell
curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank" >/dev/null
# 2) shoot: <port> <base> <email> <pass> <outDir> <vp> <route> [route ...] [flags]
node .claude/skills/verify/scripts/cdpshot.js 9222 http://host.containers.internal:5000 <email> '<password>' .tmp/n matrix /me/feed /calendar
# 3) put the evidence on the PR — one "Screenshots" comment, edited in place (flowos-ops#2270):
flowos pr attach <N> .tmp/n/*/live-*.png --caption "390/1440, light/dark"
```

## Flags and the file names

| Argument / flag | Meaning |
|---|---|
| `<vp>` | `390x844`, a list `390x844,1440x900`, or `matrix` (= 390x844 + 1440x900 × light + dark). More than one size writes `<outDir>/<WxH>/…`; one size writes `<outDir>/…` |
| `--theme=light\|dark\|light,dark\|both` | Sets both theme inputs, **asserts** `<html data-theme>` before every capture, names the file `…-<theme>.png` |
| `--public` | Anonymous visitor: cookies cleared, no login (pass `''` `''`) |
| `--cookie=name=value` | Signed in **without a password on the line** (repeatable; pass `''` `''`): copy the session cookie from the operator's own signed-in tab. Staging uses this, never a typed password. Set over CDP only, `Secure` on https |
| `--hover=hover\|none` | Refuses to shoot unless the browser can (not) hover — [`browser-containers.md`](browser-containers.md); the file name carries `-hover-<x>` |
| `--sheet` | Also writes `<outDir>/contact-sheet.html`, one self-contained file of every shot |
| `--manifest[=file.json]` | Sweep routes × viewports × accounts (positional: `<port> <base> <outDir>`). Without a file, the built-in demo sweep. Shape: `{ accounts, viewports, routes:[{path,account,label}] }`; `account:"public"` skips login; logs in once per account |
| `--pick=<file>` | The crop editor (positional route is the page with the file input): puts `<file>` — a path **inside the browser container**, `podman cp /tmp/x.jpg flowos-cdp:/tmp/x.jpg` first — in `input[type=file]`, asserts the editor opened, presses confirm with a real click, asserts it stored |

Files are `live-<route>[-<theme>][-hover-<x>].png`. `FLOWOS_SHOT_SETTLE=4000` raises the per-route settle for a page that
loads over the circuit (a page photographed mid-load reads as the page, #5122).

## What every shot has already asserted

`innerWidth` equals the width asked (the Claude-in-Chrome window ignores `resize_window` — measured 2026-11-10, #10039, so it
cannot make a 390 shot), the theme took effect on this document, the sign-in cleared the door, and the harness's negative
control passed ([`measurement-traps.md`](measurement-traps.md)). A run that cannot confirm what it claims aborts and prints no path.

`pr attach` takes PNG/JPEG/GIF/WebP (judged by content), up to 10 files / 2 MB each / 3 MB a call, and reads the files on
**your** host and sends the bytes — so it works from any machine. The images live on a private flowos-ops branch: do not attach
a shot of production data.

## Login

Login goes through the **email row**, not the phone field: `/account/sign-in` is ONE phone field (`input[name="PhoneNumber"]`,
DEC-121) and the other ways in are rows under it (`.auth-ways`; the email row is `.auth-ways [data-way="email"]`, DEC-156), whose
sheet holds `.auth-sheet #af-email input[name="Email"]`/`[name="Password"]`. The click is a REAL CDP mouse event — a synthetic
`el.click()` is ignored by the Blazor Server handlers. `fillAndSubmitLogin` does all of it, waits for the door to clear, and
**throws** if it does not (SKILL.md gate 6). The disciplines hard-gate that older versions of this page describe is gone from the app
(#10046: no `.disc-gate` under `src/Web`), so there is no gate-pass step any more.

**Seed profiles / accounts:**
- Empty (default): `dev-owner@flowos.local` / `DevOwner!2026` — Host, **no tenant**; `/admin/*` and most `/practitioner/*` gate out, `/me/*` reachable.
- Populated: restart the dev server with `FLOWOS_SEED_PROFILE=demo` for demo studios/teachers/schedules. Accounts: `sN.student@demo.flowos.ua` / `sN.teacher@demo.flowos.ua`; `s6.teacher@demo.flowos.ua` / `Demo!S6#2026`; studios `Demo!Studio#2026`.
- **The trust surfaces** (#2599): the S5 scenario conducts and SEALS one class that ended an hour ago — host + teacher + both students present. So `s5.student1@demo.flowos.ua` / `s5.student2@demo.flowos.ua` (`Demo!S5#2026`) each have a **real reflection form** at `/me/reflection/{OccurrenceId}` for the 24h after the seed ran, with two live edges (teacher · space). Get the id from the DB: `select id from attendance.act_occurrences where status = 1;`. Nothing in the app links to that route yet (#2601) — navigate to it directly. Before this, `attendance.act_occurrences` was empty and neither trust surface existed for anyone exploring the demo.

## A board against the screen — `compare-board.js` (#10121)

`cdpshot.js` photographs; it does not compare, and it refuses a board (no viewport meta, so `innerWidth` is 980).
`scripts/compare-board.js` is the comparison the #8226 verification did by hand with five throwaway scripts:

```bash
node .claude/skills/verify/scripts/compare-board.js 9222 <baseUrl> <email> '<password>' \
     http://host.containers.internal:8765/DemandEmpty.html /admin/demand 390x844 --theme=light --json=.tmp/demand.json
```

It renders the board at the same width (`mobile:false`), signs in, opens the route, dumps every visible text with
its computed font size, weight, case, colour and box on both sides, pairs them by text (in order) and prints one
line per difference: `DIFF «Попит» size 24 -> 26 · x 16 -> 32 (+16) · y 93 -> 117 (+24)`. `x`, `y` and width are
flagged beyond `--tol` / `--ytol` (default 2 px, the D52-K4a tolerance). `--click=<text>` (repeatable) opens a tab or
a sheet first. Texts on one side only are listed as `BOARD` / `LIVE`: sample data on a board (a name, a number) is a
question, not a defect.

What it is not: a verdict. The shell (header, dock, rail) is in both dumps and differs by task (#9340), so read the
main column. It does not look at the flags: run the server with the `appsettings.Staging.json` Release flags, or a
flag-off path will be compared with a flag-on board (#10083). Two controls run each time: a dump compared with itself
differs in nothing, and one changed size is found and only that one.
