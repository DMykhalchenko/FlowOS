# Help centre — articles and screenshots

Trace ID: TRC-UI-HELP-001

The help centre (`/help`, `/help/{slug}`, the help sheet that the «?» key, or the mark key of D52-K25, opens) is described by [`docs/ui/pages/help/spec.md`](../ui/pages/help/spec.md); the decision is D52-H3 in [`docs/ui/redesign/decisions-D52-owner-chat.md`](../ui/redesign/decisions-D52-owner-chat.md). This file is the author's page: how an article is written, how its pictures are taken, and what is checked.

## Write or change an article

One file per article: `docs/help/articles/<slug>.md` — the slug is the file name. The frontmatter format and every key are in the spec (*The source of an article*); the parser (`src/Web/FlowOS.Web/Help/HelpArticleParser.cs`) is strict and names the line it does not understand. A guard (`HelpArticleFilesGuardTests`) reads every file: it parses, the slug is the file name, «Далі» names existing articles, every route is a page the product has, and the `description` (what a search result says) is 90–160 characters and not repeated.

**A change that changes a user path updates the article of that path in the same PR** (Definition of Done, `AGENTS.md`). `pwsh scripts/tooling/help-check.ps1 -Changed` names the articles whose pages your change touched and whose files it did not; a change that does not alter the path says so with a line `Help: none - <reason>` in the PR body. Move `updated:` with every edit of the text.

Which paths should have an article, and which have none yet: [`main-paths.md`](main-paths.md) (#10626).

## Take the pictures

The pictures are screenshots of the real screen, not drawn: the E2E capture run (`tests/UI/FlowOS.UI.E2E.Tests/Scenarios/HelpArticleCaptureTests.cs`) walks every step of every article at 390 and 1440 px in the light and the dark theme, finds the step's `selector`, measures that element, photographs the square around it, and writes `src/Web/FlowOS.Web/wwwroot/help/shots/manifest.json` with the element's rectangle **in that picture** — the page places the number marker from it, never by hand. One run per release window, on the staging stand:

```bash
FLOWOS_STAND_STAGING_URL=<staging url> FLOWOS_E2E_BASE_URL=<staging url> \
FLOWOS_E2E_CHROMIUM_PATH=<a Chromium already on the host> \
FLOWOS_E2E_BUILD_SHA=<the commit the stand runs> \
dotnet test tests/UI/FlowOS.UI.E2E.Tests --no-build --filter "FullyQualifiedName~HelpArticleCaptureTests"
```

No login is given: the run takes each article's catalogue state (`state:` in its frontmatter, default `host-first-day` / `student-payments`), resets it to a new generation, lays the article's `overlays:` on top, signs in through the stand's signed door and releases the state before the next one (`docs/process/test-data-and-environments.md` → *The help capture reads its person and data from the catalogue*). `--no-build` matters: a build through MSBuild's reused server loses the session that taking a state needs. The personal link of «Як оплатити за посиланням» is not a variable either: the stand derives it from its secret for the booking of `student-payments` (`{stand:booking-link:demo-pays}` in the article). `FLOWOS_E2E_EMAIL` / `FLOWOS_E2E_PASSWORD` stay only as an explicit override for a stand that has no catalogue.

`FLOWOS_HELP_ARTICLE=<slug>` limits the run to one article (the other articles' pictures stay in the manifest); `FLOWOS_HELP_SHOTS_DIR` writes the pictures elsewhere; `FLOWOS_HELP_RESET=0` skips the reset to a new generation; `FLOWOS_HELP_MISS_DIR=<dir>` saves the screen of every step that missed its control, so a finding can be read as a picture. Commit the manifest and the pictures it names.

A step whose selector is not on its page is a **finding**: the page changed and the article did not. The run still writes what it could take and then fails once, naming every such step.

A page the stand or its edge answers with an error (5xx, a network error, no answer) is **not** a finding (#11635): the run waits and asks again (20, 40 and 60 seconds; once the stand has used them up, each following step asks once until a page opens again), and lists what still failed apart, as the stand being unavailable. Run those articles again with `FLOWOS_HELP_ARTICLE` after the stand is back.

## What is checked

* `pwsh scripts/tooling/help-check.ps1 -Staleness` — for each article, the pages its routes name are compared with the manifest's `commit` (the build the pictures were taken on) through git: a page changed after it is a finding, an article without pictures is a finding, a commit this checkout does not have is «cannot tell». Report mode; `-Strict` makes findings exit 2.
* `pwsh tests/Scripts/Test-HelpCheck.ps1` — the script's own test, including the cases where it must say «no».
* `HelpCaptureGeometryTests` (tests/UI, no browser) — the clip and the marker arithmetic and the manifest the run writes being the one the page reads.
