# Help centre (`/help`, `/help/{slug}`, the «?» sheet) — page spec

| field | value |
|---|---|
| **Routes** | `/help` (the list), `/help/{slug}` (one article) |
| **Page files** | `src/Web/FlowOS.Web/Components/Pages/Public/HelpIndexPage.razor`, `HelpArticlePage.razor`; the app's `src/App/FlowOS.App/Components/Pages/HelpPage.razor` (#14041); shared, in `FlowOS.Web.UI/Components/Pages/Help/`: `HelpIndexView.razor` (the list), `HelpArticleBody.razor` (an article or «Такої статті немає»), `HelpReader.razor` (the app's read), `HelpFrame.razor` (list column + page), `HelpArticleView.razor` (the article), `HelpShotFigure.razor` (a picture with its marker) |
| **Layout** | `ReadingLayout` — no app chrome; a signed-out reader sees the same page |
| **Auth** | anon (`@attribute [AllowAnonymous]`) |
| **Archetype** | Public reading page |
| **Boards** | [`HelpArticle`](../../redesign/canvas/HelpArticle.html) (390), [`DeskHelpArticle`](../../redesign/canvas/DeskHelpArticle.html) (1440), [`HelpSheet`](../../redesign/canvas/HelpSheet.html) (390, the «?» sheet — layer 2), `WaiterKey`, `WaiterMenu`, `DeskWaiterMenu` (the mark key and «Чим допомогти?», #13702) — via [`board-index.md`](../../redesign/board-index.md) |
| **Decision** | D52-H3, D52-K25 (DEC-453) — [`decisions-D52-owner-chat.md`](../../redesign/decisions-D52-owner-chat.md) |
| **Status** | pages: #9893 layer 1 (merged) · the «?» key and the sheet: layer 2 · the first 10 articles: layer 3 (merged or open, see #9893) · screenshots + checks: layer 4 (the capture run, `help-check.ps1`, the rule) — the pictures themselves wait for the first staging run (`docs/help/README.md`) |

## Purpose

A person looks for the answer where they got stuck, so the help is inside the product and public (no sign-in): `/help` for the list, `/help/{slug}` for one article, and on a page a «?» key that opens the article of that page as a sheet («Відкрити повністю ›» goes to `/help/{slug}`). No separate platform (Notion, GitBook, Intercom) — D52-H3.

## An article

**One task, 3–6 steps.** A step has a short action title, one or two lines, and — when the capture run has taken one — a picture with a numbered marker on the control. Above the steps: the role and the section (`ВИКЛАДАННЯ · РОЗКЛАД`), the title, and the line «N кроки · M хвилин · оновлено 9 лист. 2026» (plurals by `HelpFormat`). Below: «Чи допомогла стаття?» (Так · Ні — a counter by article, `flowos_help_article_votes`, nothing else is stored) and «Далі» — up to three related articles.

### The source of an article

A markdown file `docs/help/articles/<slug>.md`, embedded in the web image (`FlowOS.Web.csproj`, the way the changelog is), so `/help` shows exactly what shipped. Frontmatter (a strict YAML subset, `HelpArticleParser`):

| key | meaning |
|---|---|
| `slug` | URL part, `a-z 0-9 -`, equals the file name |
| `title` | «Як …» — the page title and the list entry |
| `description` | one sentence for a search result, a link preview and `/llms.txt` (#14050): what the article helps to do, 90–160 characters, its own for each article. The page does not draw it, so a change of it alone does not move `updated` |
| `role` | `learning` (Навчання) · `teaching` (Викладання) · `space` (Простір) — the group in the list |
| `section` | the product area shown in the eyebrow |
| `route` | the app path the article belongs to — the «?» key on that page opens this article (layer 2) |
| `minutes`, `updated` | the meta line; `updated` is `yyyy-MM-dd` and moves with every edit of the text |
| `related` | `[slug, slug]` — the «Далі» list, at most three shown |
| `state`, `overlays` | optional, for the capture run (FlowOS#11048, D9): `state` is the stand-catalogue state whose studio and account the steps' selectors need (default: the run's default for the article's role); `overlays` is a `[state, state]` list the run resets, in order, AFTER it — rows the article needs on top of another state's studio that the state's own scenarios do not make (`stand-help-capture`: the rules row, a hall for rent). A guard checks that each name is a catalogue state of the right side |
| `flag` | optional: the name of a release flag (`Release.…`). The article is published — listed, searched, opened, the «?» key — only where that flag is on; an unknown name publishes nothing, and a guard checks the name is a declared flag |
| `steps` | 3–6 items: `title`, `text`, `selector` (the control the marker sits on), optional `route` (the page of this step when it differs from the article's; a template like `/s/{slug}/classes` is allowed, `{x}` standing for one segment) `at` (the concrete path the capture run opens for a templated route) and `do` (what the capture run does first, for a step whose screen is reached by a tap, not an address: actions separated by ` ;; ` — `click SEL`, `?click SEL` (only if the control is there), `fill SEL = text`, `key NAME` — a key pressed on the page, e.g. `Escape` closes a sheet) |

The body after the second `---` is an optional markdown intro, shown under the meta line.

A file that does not parse is not published and is listed in `IHelpCatalogue.Failed`; an architecture guard (layer 3) keeps that list empty.

### The pictures

Step pictures are **screenshots of the real screen, not drawn**: the staging E2E run (`tests/UI/`, layer 4) takes them per release window, 390 and 1440 px, light and dark, walking the steps by their `selector`s. The run writes `wwwroot/help/shots/manifest.json` — for each picture its file, size, and the **rectangle of the marked control in that picture, measured in the same run**. The page places the marker from that rectangle (`HelpShotFigure`): a green 26-px dot with a white halo in a 46-px ring, centred on the control. The picture holds the WHOLE control: 390 CSS px around it, or the control with 16 px of air when it is wider or taller (a row of a 1440 screen), never its middle; a picture whose longer side would pass 800 px is taken at one pixel per CSS pixel instead of two, and the figure scales it by the size the manifest records. A marker is never placed by hand. Until a run has produced the pictures a step is shown without one — the text still reads. How to run it, what it needs and what it checks: [`docs/help/README.md`](../../../help/README.md).

**Staleness.** The manifest names the `commit` of the stand it photographed. `scripts/tooling/help-check.ps1 -Staleness` asks git whether a page an article describes changed after that commit — the page changed and the picture did not is a finding, not a silent decay; `-Changed` is the same pairing for the text (a page changed, its article did not).

## The index `/help` (boards HelpIndex, DeskHelpIndex · D52-H3a, D52-V1)

The h1 «Довідка», one fact sentence — «Довідка FlowOS: як записатися, оплатити, створити заняття, здати зал — {N} статей.», where {N} is the catalogue's own count with its Ukrainian plural — and the same words as the page description; a search; the articles by role, three a role and «Усі N ›» (a role with three or fewer has no button; a search shows every match). From 1024 px the role groups stand side by side in a 960-px column. The roles drawn on the board that the catalogue does not have (the board's «Обліковий запис») are not drawn: a group exists only when an article of that role does (#10025).

## The «?» key and the sheet «Довідка» (board HelpSheet)

* **The key** — `FlowHelpKey` in the app header's action row (`MainLayout`, authenticated shell): a round 44-px key with a «?», the header's own key style (D52-K2: raised glyph; pressed in while the sheet is open), accessible name «Довідка про цю сторінку». It is drawn **only on a page an article speaks of** (below) — a key that opens nothing would be a dead key.
* **Which article** — `IHelpCatalogue.ForRoute(path)`: the article whose own `route` is the page's path (query, fragment, trailing slash and case ignored); otherwise the first article one of whose **steps** is on that page (`route:` of a step — an app path, a template such as `/s/{slug}/classes` allowed, `at:` is the concrete path the capture opens — the series wizard at `/admin/schedule/new` belongs to «Як створити серію занять» whose article route is `/calendar`). Ties go to the file order. No article → no key.
* **The sheet** — `HelpSheet` in the shell root, a `FlowSheet` (scrim, Escape, swipe down close it): the eyebrow «ДОВІДКА» on the left and «Відкрити повністю ›» (→ `/help/{slug}`) on the right, then the article's title and steps (`HelpArticleView` with `Compact`: no eyebrow, meta line, vote or «Далі»). A navigation closes it (`HelpSheetState`).
* **From 1024 px with the desktop rail** (board [`DeskHelpPanel`](../../redesign/canvas/DeskHelpPanel.html), owner 19.11, variant c, D52-D1; placement owner 11.12, option 1): the header is not drawn, so the key stands in the page's own head row, 44 px, left of that page's keys — never in the rail, never over a page control. A press opens the help as the content of the right-hand panel; the key is pressed in while it is open, and a second press, the scrim or Escape closes it. Pages whose head is `FlowHeadActions` get it from that component (#10828 layer 3c-1); the other pages with an article place it at the right end of their own head row (layer 3c-2): `FlowCreatePanel` and the event wizard at the right end of their title row (the key stays put while the step's name changes), on `/settings` the head of the right panel — the open section's name under its group, the key at the right end of that row (layer 3c-3, owner 11.12: the list is navigation, the panel is the page), and the list pages of payments, demand, halls, plans, students and tariffs.

## The mark key and «Чим допомогти?» (D52-K25, DEC-453, boards WaiterKey, WaiterMenu, DeskWaiterMenu)

Behind the default-off release flag `Release.Help.Choice`; the app always has the mark and never the «?» key (#14041). With the flag off the «?» key above stands as described. With it on:

* **The key** is the mark (`FlowWaiterMark`, at rest) in the place of «?», accessible name «Допомога», on EVERY page of a signed-in person, whether or not an article speaks of the page: first in the header below 1024 px, in the page's own head from 1024 px with the caption «Допомога», left of the page's keys. A page without an article has `<FlowHelpKey Head="true" MarkOnly="true" />` in its head: it draws nothing with the flag off. `HelpKeyEveryPageGuardTests` fails for a new page of the shell without the key. Below 340 px the header keys stand 8 px apart.
* **The press** opens `HelpChoicePanel` in the same `FlowSheet` (a sheet on a phone, the right panel from 1024 px): at most three actions from the person's own data, the help search, the article of this page, «Уся довідка».
* **The actions** come from `IHelpChoiceClient`, read at the press: «Записатися знову» (with nothing booked ahead, the class «Актуальне» offers, D52-X108: `INextClassReader`; otherwise the next open date of the series of the last class), «Моє наступне заняття», «Знайти інше заняття». An action without data is not shown. An action is a link: it opens a page or the class sheet, and never books, pays or gives a consent.
* **The search** shows at most five articles in the place of the page's article; nothing found → one line says so.
* **An article** opens in the same sheet with «‹ Чим допомогти?» above its title: one press returns to the choice, and the focus goes with it.
* **Tone:** the calm mark without a face when the person's last class or any upcoming one is of a sensitive or unknown discipline (`WaiterHintPolicy.Tone`); otherwise the face, also for a person with no classes yet (board WaiterMenuNew).
* The mark never speaks first here. The one place where it does is after a class ([`FlowWaiterMascot`](../../components/FlowWaiterMascot/spec.md)).

## Layout

* **390:** `/help` is the list — the title «Довідка», a search field, the articles grouped by role. An article is its own page with «‹ Довідка» above it; one column, 16 px side padding; the picture is 300 px wide, centred.
* **1440 (from 1024):** a 300-px column on the left (the title, the search, the groups; the open article bold and green) with a hairline on its right, and the article in a 680-px column centred in the rest. No app chrome.

## States

* **list:** with a query, only the matching articles (every word must occur in the title, the section or a step title); nothing found → «Нічого не знайдено — спробуйте інше слово.»
* **article not found** (`/help/{unknown}`): «Такої статті немає», a link «Усі статті».
* **vote:** the two keys are replaced by «Дякуємо за відповідь.»
* **no pictures yet:** the step has its text only.

## Open questions for the owner (no board)

* `/help` on the phone and its empty main column from 1024 are not drawn — the list column of `DeskHelpArticle` is used full-width on the phone, and on 1440 the main column holds the line «Оберіть статтю ліворуч.»
