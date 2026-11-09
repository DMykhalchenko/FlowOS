# Help centre (`/help`, `/help/{slug}`, the «?» sheet) — page spec

| field | value |
|---|---|
| **Routes** | `/help` (the list), `/help/{slug}` (one article) |
| **Page files** | `src/Web/FlowOS.Web/Components/Pages/Public/HelpIndexPage.razor`, `HelpArticlePage.razor`; shared, in `Components/Pages/Help/`: `HelpFrame.razor` (list column + page), `HelpArticleView.razor` (the article), `HelpShotFigure.razor` (a picture with its marker) |
| **Layout** | `ReadingLayout` — no app chrome; a signed-out reader sees the same page |
| **Auth** | anon (`@attribute [AllowAnonymous]`) |
| **Archetype** | Public reading page |
| **Boards** | [`HelpArticle`](../../redesign/canvas/HelpArticle.html) (390), [`DeskHelpArticle`](../../redesign/canvas/DeskHelpArticle.html) (1440), [`HelpSheet`](../../redesign/canvas/HelpSheet.html) (390, the «?» sheet — layer 2) — via [`board-index.md`](../../redesign/board-index.md) |
| **Decision** | D52-H3 — [`decisions-D52-owner-chat.md`](../../redesign/decisions-D52-owner-chat.md) |
| **Status** | pages: #9893 layer 1 · the «?» sheet: layer 2 · the first 10 articles: layer 3 · screenshots + checks: layer 4 |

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
| `role` | `learning` (Навчання) · `teaching` (Викладання) · `space` (Простір) — the group in the list |
| `section` | the product area shown in the eyebrow |
| `route` | the app path the article belongs to — the «?» key on that page opens this article (layer 2) |
| `minutes`, `updated` | the meta line; `updated` is `yyyy-MM-dd` and moves with every edit of the text |
| `related` | `[slug, slug]` — the «Далі» list, at most three shown |
| `steps` | 3–6 items: `title`, `text`, `selector` (the control the marker sits on), optional `route` (the page of this step when it differs from the article's) |

The body after the second `---` is an optional markdown intro, shown under the meta line.

A file that does not parse is not published and is listed in `IHelpCatalogue.Failed`; an architecture guard (layer 3) keeps that list empty.

### The pictures

Step pictures are **screenshots of the real screen, not drawn**: the staging E2E run (`tests/UI/`, layer 4) takes them per release window, 390 and 1440 px, light and dark, walking the steps by their `selector`s. The run writes `wwwroot/help/shots/manifest.json` — for each picture its file, size, and the **rectangle of the marked control in that picture, measured in the same run**. The page places the marker from that rectangle (`HelpShotFigure`): a green 26-px dot with a white halo in a 46-px ring, centred on the control. A marker is never placed by hand. Until a run has produced the pictures a step is shown without one — the text still reads.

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
* Where the «?» key sits on a page is not drawn — see layer 2.
