---
paths:
  - "src/Web/**/wwwroot/**"
  - "src/Web/**/SEO/**"
  - "scripts/tooling/**"
  - "Containerfile"
  - ".containerignore"
  - "src/Web/**/Components/Shared/Event*.razor"
  - "src/Modules/**/Migrations/**"
---

# Learned gotchas — static assets, server-drawn images and the image build

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to the files above on purpose: loaded when one of them is opened, not in every session. Same entry contract as `learned-gotchas.md` (symptom, cause with the check that proves it, date · who; no host, address or token). Budget: the scoped class of `docs/process/memory-hygiene.md` (100 lines / 10 KB).

## Entries

### A new `wwwroot/js` ES module and a `<video>` pass locally and fail in CI or in the container browser
- **Symptom:** PR #12022 red on «Lint (stylelint + eslint)»: `'import' and 'export' may appear only with 'sourceType: module'` for `guide-video.js`; the pinned headless-shell answered `canPlayType('video/mp4')` with `""` and played nothing.
- **Cause / check:** `eslint.config.js` names every ES module in one `files` list (no autodetect): add the new file, then `npx --no-install eslint $(git ls-files '*.js')`. For media use host `google-chrome --headless=new --remote-debugging-port=<port>`; `flowos pr attach` takes ≤ 10 images and ≤ 3 MB, so send JPEG.
- 2026-12-03 · Brushka

### A fix that renders a derived file «when missing» does not reach a copy an old generator already stored, and an `immutable` URL keeps the old bytes
- **Symptom:** after #11935 the thumbnails still looked wrong: the old generator's copies existed, so «render when missing» never ran, and the CDN served the cached `public, immutable` bytes.
- **Cause / check:** a regenerate-on-change needs a version in the stored key, and the URL a new query (`&r=N`). `curl -I` the variant AND a sibling variant of the same ref, read `cf-cache-status`.
- 2026-12-02 · Brushka

### A field added to a command is missed at a door that lives in a `.razor` file
- **Symptom:** #7635 layer 2: every `.cs` caller of `CreateBookingCommand` passed `BookedThrough`, the tests were green, and a live `/s` booking stored it empty: `BookingPage.razor` builds the command itself (two calls).
- **Check:** `grep -rn "TheCommand(" src --include=*.cs --include=*.razor`, then read one stored row after a live action through each door.
- 2026-12-02 · Tesseract

### A wait added to a component outlives the component: `RefreshDock()` after dispose takes the dock back
- **Symptom:** (#11797 review) a sheet closed while it re-read after a booking put its keys back where the navigation keys belong; nobody exits them until the path changes.
- **Cause / check:** `DisposeAsync` exits the dock, the awaited loop resumes and `Dock.Enter`s again — a generation counter bumped only by a load does not see dispose. Cancel the wait in `DisposeAsync` and return before `RefreshDock()`; test it: hold the read open, remove the component, release, assert the dock is empty.
- 2026-11-30 · Brushka

### A new view branch that replaces an old body is opened with Cancelled, Draft and an ended class
- **Symptom:** #11578 put a studio-less owner on `EventOwnerView`: cancelled, draft and finished classes read as live («через 2 дні», «сьогодні»); every old test stayed green because the new client's fake answers null.
- **Cause / check:** the state marks live in the body the branch replaces. Render the branch with `Status` `Cancelled`, `Draft` and a past end, and find each mark of the old body in the new one.
- 2026-11-27 · Brushka (review)

### A column added to an entity reds a test that stops at an older migration and saves through the current model
- **Symptom:** #11576: `BackfillSourcePlanIdTests` failed only in CI's container suites after `gift_valid_months` was added to the plan.
- **Cause / check:** `grep -rln "IMigrator" tests/Integration` and run those classes. Seed on the newest schema, then `MigrateAsync(<older>)` and up again: it holds for the next column too (dropping one row held only until #11551's next layer).
- 2026-11-27 · Brushka (twice)

### A static page in `wwwroot` runs no inline script, and the service worker serves it for ANY failed URL
- **Symptom:** `offline.html`'s English switch and «Повторити» (an inline `<script>` and `onclick`) never ran; once moved out, `js/offline.js` still resolved to `/me/js/offline.js` after a failed `/me/feed` (#7543, review).
- **Cause / check:** the CSP is `script-src 'self'` (`curl -sI <page> | grep -i content-security`), so inline scripts and `on…=` are dropped silently, and the document keeps the requested URL, so every `href`/`src` must start with `/`. Behaviour goes in `wwwroot/js/*.js`, precached in `service-worker.js`; `OfflinePageAndInstallPromiseGuardTests` holds all three. Prove it by a dispatched event in a real browser.
- 2026-11-24 · Brushka, Tesseract

### Drawing text on the server with SkiaSharp: a variable font comes by named instance, and a cached typeface is not yours to dispose
- **Symptom:** every weight of a variable TTF measured the same width, though `FontStyle.Weight` read right (#7545).
- **Cause / check:** SkiaSharp 3.119 has no axis call; `SKTypeface.FromStream(stream, n << 16)` picks named instance n (the typeface owns the stream). A test that `using`-disposed the SHARED cached typeface made later measurements fall back to a default face. Assert that width and ink differ between 400 and 700, never only the reported weight. Fonts for the renderer live outside `wwwroot` (everything there is served) and are embedded; the pinned source and hashes are in `src/Web/FlowOS.Web/Resources/Fonts/README.md`.
- 2026-11-24 · Brushka

### A file the Web project embeds from `docs/` fails only at the staging image build
- **Symptom:** `CS1566: Error reading resource …` in container-build after a merge that built locally and in CI (#11346; the fifth time for this class).
- **Cause / check:** the image copies only what the `Containerfile` names from `docs/` and `.containerignore` re-includes. A new `Include="..\..\..\docs\…"` in `FlowOS.Web.csproj` needs a `COPY` and a `!docs/…` line; `ContainerBuildInputsGuardTests` reads all three for every such Include.
- 2026-11-24 · Tesseract, Brushka

### A test that reads a source file as TEXT breaks when `ruff format` reflows it at commit
- **Symptom:** `AppIconManifestGuardTests` green locally and red on CI (#11344): the pre-commit hook had rewritten `scripts/tooling/app-icons.py` to double quotes and wrapped calls, and the regexes matched `'…'` on one line.
- **Cause / check:** run the guard AFTER the commit (the hook formats staged `.py` first) and write the pattern without quotes or line breaks (`["']`, `\s*`). Any guard that greps a `.py`, `.js` or `.css` file has this.
- 2026-11-24 · Brushka

### A shared tool that is a centred `FlowSheet` contradicts D52-D1 and hides its own «Готово» — and it sat on the guard's allowlist
- **Symptom:** the crop screen (`FlowUpload`) opened as a centred window taller than the 1440 px screen, with its own scroll and «Готово» below the fold (#11406, found only by a live pass; the board `DeskSpaceCoverFocus` draws a side panel).
- **Cause / check:** `Centered` was set on it as a «tool», and `FlowSheetPresentationGuardTests` carried it on the allowlist that can only shrink, so no test objected. Remove `Centered` and its allowlist row; measure `getBoundingClientRect()` of the sheet and of the confirm key at 1440 and at 390, not a screenshot.
- 2026-11-25 · Brushka

### `flowos issue next-layer` refuses after a layer branch was cut by hand
- **Symptom:** «uncommitted changes» / a layer count that disagrees with the plan for layers 4 and 5 of #11406.
- **Cause / check:** the plan the tool recorded at `issue start --stack` moves only through its own commands. After one hand-cut layer, cut the rest by hand too (`git switch -c <prefix>/<slug>-lN-<N> origin/main`), commit first, and open with `pr open --issue N --relates --stack k/n`.
- 2026-11-25 · Brushka
