# Feature pages — one page per feature

Trace ID: TRC-UI-FEATURES-001

`docs/features/<feature>.md` is the one page that says what a feature is: for whom, what it does, the steps with the screen on a phone and on a desktop, the rules it keeps (with the decisions that make them rules), and what is not there and why. D44-F1 / DEC-347 (`docs/ui/redesign/decisions-D44-delivery-process.md`, `docs/domain/decision-log.md`). It is written in the PR of the feature, the same way the help article is (`AGENTS.md` → Definition of Done); the help centre for people (`docs/help/`) is a separate thing and does not read these pages yet (D44-F3 is its own decision).

A feature page is **not** a spec of a component (`docs/ui/components/<Name>/spec.md`) and **not** a board. The spec says how one component behaves; the board is the only visual source; this page says what a person can do and where each rule comes from.

## The template

Copy [`_template.md`](_template.md). The header is a block of `key: value` lines before the first heading:

| Key | Meaning |
|---|---|
| `Trace ID` | `TRC-FEATURE-<AREA>-<NNN>` |
| `Boards` | the files in `docs/ui/redesign/canvas/` the feature is drawn on |
| `Decisions` | the DEC / D-numbers the rules below come from |
| `account` | the seeded demo account the shots are taken as (a host, a student, `public`); never a real person |
| `screens` | the list the recipe shoots: `<id> = <route>` per line, ids used in the steps |

## The recipe — the pictures are taken, not drawn

The shots are produced by [`cdpshot.js`](../../.claude/skills/verify/scripts/cdpshot.js) (raw Chrome DevTools Protocol; Playwright's Chromium does not start on the agent hosts), on the **demo seed**, in the light and dark theme, on a phone (390 px) and a desktop (1440 px). They are generated into `.tmp/features/<feature>/` and are **not committed**; a page names a picture by its screen id. Never a real person's data: the demo seed holds only invented people (`*@demo.flowos.ua`, `*@vstand.flowos.ua`), and a page that needs a state the seed lacks says which seed scenario or catalogue state it was taken on (`.claude/skills/verify/references/credentials.md`).

```bash
# once per clone
npm ci

# 1) a browser (CDP on 9222) and a server on the demo seed — references/browser-containers.md, references/dev-server.md
#    the server: FLOWOS_SEED_PROFILE=demo, ASPNETCORE_ENVIRONMENT=Development, port 5000

# 2) every screen of a page, as the page's account, four pictures each (390/1440 × light/dark)
node .claude/skills/verify/scripts/cdpshot.js 9222 http://host.containers.internal:5000 \
  <account email> '<its password, read from credentials.md>' .tmp/features/<feature> matrix <route> [<route> ...] --sheet

# a public page needs no login
node .claude/skills/verify/scripts/cdpshot.js 9222 http://host.containers.internal:5000 '' '' \
  .tmp/features/<feature> matrix <route> --public --sheet
```

**What the first run of this recipe found (2026-12-13, on `booking-button.md`):**

- **A local server has the release flags off.** A page behind a flag answers «Сервіс тимчасово недоступний» or not at all; start the server with the flag on as an environment variable (`Release__Booking__EmbedWidget=true` for the widget) and say so on the page.
- **The shared local database can hold rows its keys no longer open** (`Seed scenario … failed`, `key … was not found in the key ring` in `.tmp/devserver.log`), which gives the same «Сервіс тимчасово недоступний». Use a scratch database for the run (`create database flowos_<issue>` in `flowos_db_1`, `ConnectionStrings__Platform` and `__Integrations` pointing at it); never reset the shared one.
- **An embedded page carries its own theme** (`?theme=dark`), not the document's, so `--theme=dark` alone is refused («asked dark, documentElement=light»). Shoot it as two runs: `<route>` with `--theme=light` and `<route>?theme=dark` with `--theme=dark`.
- **A settings page scrolls inside its panel,** so a shot of `/settings?active=integrations` shows the top of the section; a group lower down is not in the picture. Take that group with a probe that scrolls it into view (`.claude/skills/verify/scripts/_harness.js`) and say so in the step.

`matrix` is 390×844 + 1440×900 × light + dark; the files are `.tmp/features/<feature>/<WxH>/live-<route>-<theme>.png`, and `--sheet` writes `contact-sheet.html`, every shot in one file, to look through. Each shot has already asserted its width, its theme and that the sign-in door is gone before it prints a path (`.claude/skills/verify/SKILL.md`, gates 1–6) — a run that cannot confirm that prints none.

**Beside the board.** To check the implementation against its board, shoot the page and the board at the same size (`.claude/skills/verify/scripts/compare-board.js`; the board's name is the «Доска» column of `docs/ui/redesign/flowos-screen-map-2026-10-13.md` plus `.html`) — D44-F2.

**On a pull request.** Put the pictures on the PR with `flowos pr attach <N> <files> --caption "390/1440, light/dark"` (flowos-ops#2270), not in the repository.

**Not built yet.** `flowos docs screenshots` (D44-T3, in the private `flowos-ops`) would run this from the `screens` list of every page; until it exists the commands above are the recipe, and the list in the header is what it will read.

## The pages

| Page | Feature |
|---|---|
| [`booking-button.md`](booking-button.md) | «Кнопка запису» on a studio's own site — the widget settings and what the visitor gets |
