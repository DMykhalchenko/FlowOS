# Import schedule (`/admin/schedule/import`) — page spec

> **D21 (DEC-251, DEC-254, owner 2026-10-13):** the import goes to drafts and stops at the row («Рядок N з M», «Виправити / Пропустити»); skipped rows are kept in «Пропущено»; an unknown leader name opens «Немає серед викладачів та інструкторів простору».

| field | value |
|---|---|
| **Route** | `/admin/schedule/import` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Scheduling/ImportSchedulePage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) · host-only affordance (see *Entry point*) |
| **Archetype** | **form** (component-canon §4a) — a create surface, batch-shaped. Not a list, not a feed cell. |
| **Board** | `canvas/ImportSched.html`, `canvas/ImportSchedTemplate.html`, `canvas/ImportAsk.html`, `canvas/ImportAskName.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Canon** | component-canon §4a (flat line-fields + action dock) · §0 (lines, not boxes) · page-canon §6 (why this is a form and not a cell) · §8 (required states) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | authored spec-first for #4338, before any Razor code (AGENTS.md hard gate). |

## Purpose

A studio onboarding onto FlowOS already has its schedule — in a spreadsheet, or as a table in a
Telegram message. Retyping it one class at a time through `/admin/schedule/new` is the single
largest cost of the first day (#4335). This surface takes that table **as it already exists**,
shows the host exactly what the system read from every line, lets them fix what did not resolve,
and creates the classes in one confirm.

## Why this is a form, not a feed cell

page-canon §6 folds every `/admin/*` management **list** into a feed cell, and this page shows rows
in a list. It is still a **form**, for the reason §6's own table gives: *a form is not a list; it
has nothing to project*. Nothing here exists yet. The review rows are not domain objects with a
next-move — they are **the unsubmitted content of one create action**, the same way the Учасники
section of `/admin/schedule/new` is a list of rows inside a form. They become projectable the
moment they are confirmed, and at that moment they appear in the «Заняття» cell, which is where
the host is sent.

## Why not `FlowDataGrid` (deviation from #4338's task text, deliberate)

#4338 names `FlowDataGrid` for the review table. **This spec does not use it**, on two grounds:

1. **Canon forbids investing in it.** `components/FlowDataGrid/spec.md`: *«Slated for withdrawal
   (#2473) … when the last consumer folds, this component is dead code and must be deleted, not
   left as a zombie primitive for someone to "reuse" … do not invest in it.»* Adding a new consumer
   is exactly what that line forbids, and it would move the component's withdrawal further away
   rather than closer.
2. **A ten-column table is not readable at 390px**, and mobile-first is not optional here. A host
   pasting a schedule from Telegram is very often *on the phone that received it*.

The review row instead reuses the **§4a participant-row idiom** already in this form family
(`FlowParticipants`): avatar-slot · title · detail line · trailing affordance, stacked one per input
line. At ≥ `md` the same row lays its parsed fields out horizontally; the markup does not change.

## Entry point

One: an `AssistRow` (`Icon="content"`) in the **«Заняття» feed cell** (`FeedRole.Slots`), directly
under the existing «Нове заняття» row — the cell that replaced the retired `/admin/schedule` list.
That is where a host already goes to see and add classes, so it is where the bulk alternative
belongs. The row is rendered on the same gate as the cell itself.

Deliberately **not** added: a second entry on `/admin/schedule/new`. The person mid-form is the one
most likely to want it, and that is worth its own decision with the owner rather than a quiet
second doorway — recorded in *Discrepancies* below, not silently dropped.

## The three states of one surface

This is a wizard, and it is **one page**, not three routes. The dock is what changes.

| Step | Body | Dock |
|---|---|---|
| **Paste** | the format help line · the paste textarea · the «Завантажити .csv» trigger | `Скасувати · Розпізнати` |
| **Review** | the batch defaults (Зал / Викладач) · the «Назад до тексту» link · one review row per input line · the attention note | `Скасувати · Створити N` |
| **Result** | the same rows, each carrying its outcome · the summary line | `Скасувати · Готово` |

**The dock's left key is always «Скасувати», and it LEAVES the surface** — that is what §4a's cancel
key means, and a key that meant "leave" on one step and "back one step" on the next would be the
same slot saying two different things. So **«Назад до тексту» is a `flow-btn-link` in the body**, at
the top of the review step, in the same idiom as the sibling form's `cs-save-as-draft` key. Going
back keeps the pasted text verbatim; that is load-bearing, not a convenience, because it is the
escape hatch for the skipped-header case below.

**The confirm key's label changes as the host works** — «Розпізнати» → «Створити 12» → «Створити 13».
`FlowCreatePanel` re-synced the dock only when `CanSave` or the danger key changed, so a changed
`SaveLabel` never reached it and the key silently understated what pressing it would do — the one
thing that label exists to make honest. Fixed in the panel (#4338), which is shared: every form
whose confirm label is computed now gets it.

## Step 1 — Paste

> **From 1024 px — column 760 plus a live card (D52-M1, #9665 layer 2).** The form column holds the title, one line, the field «Розклад» stretched to the foot (12 rows at the least) and «+ Завантажити .csv» under it; the instruction leaves the column. At its right stands the `Summary` slot of the wide form (as `DeskWizard`): before anything is pasted — «Як підготувати таблицю» (the column order, the example row, «Завантажити шаблон .csv»); after the text is committed — «Розпізнано N занять · M рядків з помилками», the first three rows as they will become classes, and each failed row in rose with its row number. The parser is read-only, so it runs when the field commits (on change, as `FlowTextarea` binds); nothing is created until «Розпізнати» opens the review. Below 1024 px there is no card and the instruction stays over the field.

- **Format help, above the field, always visible.** The parser has a fixed v1 column order and no
  header-mapping UI (`ParseScheduleImportHandler`, open question #1), so the order is not
  discoverable from the surface — it has to be *stated*, or the feature is unusable:
  **Назва · Дата · Початок · Кінець · Місткість · Дисципліна**, then optional
  **Зал · Викладач · Ціна · Опис**. One greyed example line sits under it in `--sumi-4`.
- **«Завантажити шаблон .csv»** (#9123, board `ImportSchedTemplate`) is a `flow-btn-link` under the format help and its example line, above the source tabs, so it serves both «Вставити» and «Файл CSV». It downloads one file: the header is the parser's column order (the six required columns, then the four optional), plus one example row. One template for studio and independent teacher alike — the optional columns cover both. A file filled in from it must parse with no column error.
- **The field is a `FlowTextarea`** (`name="import-raw"`, `Rows="10"`), label «Розклад». Tab,
  semicolon and comma all work and the host is not asked which they have — the parser detects the
  delimiter per line.
- **«Завантажити .csv»** is a `FlowUpload` (`accept=".csv,text/csv"`, 1 MB). It reads the file's
  text **into the textarea** and nothing else, so the host sees and can edit exactly what will be
  parsed — one source of truth, no hidden second input. Three details that decide whether that
  sentence is true:
  - The textarea is **re-keyed** on load. `FlowTextarea` renders its value as the element's *child
    text*, and a textarea the host has already typed into is dirty — a later child-text update
    changes only `defaultValue`, leaving the typed text on screen while the parse runs on the file.
  - The file is decoded as UTF-8 with a **throwing** decoder. A `.csv` exported from Excel on a
    Ukrainian Windows machine is commonly CP1251 with no BOM, and a permissive decoder turns every
    Cyrillic title into replacement characters — which then fail as `discipline_unknown` and point
    the host at the wrong problem. Refusing the file names the real one. (Decoding CP1251 would
    need `System.Text.Encoding.CodePages`; saying so honestly needs nothing.)
  - Reading is wrapped. An aborted or multi-file pick throws out of the `EventCallback` and takes
    the **circuit** down — the whole page, for a bad file.
- The confirm key is pressable whenever the textarea is non-empty; an empty paste reports what is
  missing rather than sitting inert (#3650).

## Step 2 — Review

**One row per input line, in input order, never fewer.** `ScheduleImportResult.Rows` contains a
result for every non-blank line — that is the parser's central promise, and this surface is where
it is kept or broken.

### The four row states

| State | Render | Confirmable |
|---|---|---|
| **ready** | element dot + discipline · **title** · `дата · час · зал · викладач · N місць` detail line · price when set | ✓ |
| **needs attention** | the ready render **plus** the inline select(s) it is waiting on, and a `--ouchre-ink` marker naming what is missing | only once filled |
| **failed** | the row's **raw text** in `--sumi-3` monospace-free, and the localized parse error in `--ouchre-ink` | ✗ (never) |
| **skipped header** | muted (`--sumi-4`), «Перший рядок прийнято за заголовок — не імпортуємо», and the remedy: «Якщо це дані, поверніться і додайте рядок із назвами колонок» | ✗ |

The **skipped-header** row exists because of the peer-review finding on #4339: the heuristic can be
wrong about a genuinely malformed first data row, and a row that vanishes silently at parse time
is the exact defect #4339 fixed one layer down. Rendering it as merely absent — or folding it in
with the failures — would reintroduce it here. It is shown, muted, and it **names its own escape
hatch**: the host goes back, adds a real header line above their data, and re-parses. No
Application change is needed for that, which is why none is made.

### Unmatched hall / instructor — never guessed

`ScheduleImportDraftSlot` carries either a resolved id or the raw unmatched name. The two cases
are **not** the same and are not rendered the same:

- **Named but unmatched** (`UnmatchedHallName` / `UnmatchedInstructorName` set) — the row shows
  «зал не знайдено: "<name>"» and an empty inline `FlowSelect`. Defaulting here would silently put
  the class in the wrong room; the parser refused to guess, and the UI must not undo that refusal.
- **Nothing named at all** — for the **hall**, the studio's first hall is preselected, exactly as
  the manual create form preselects it (#2825 (4)), and the row *shows which hall it is*. For the
  **instructor** there is no such default (a studio has many teachers and no first one), so the row
  asks.

**A row with no instructor is never created.** `ScheduleSlot.InstructorId` is nullable at the
domain, so nothing server-side would stop it — but «Студія» and «Розклад» both filter on
`InstructorId.HasValue`, so a teacherless class is invisible in the app, which is precisely the
trap #2532 was filed for. Importing thirty invisible classes would look like a successful import
and be a silent failure. Same policy as the manual form (#3261): **required in the Web layer, not
in the aggregate.**

### Every row's assignment is visible and correctable

Both selects render on **every parsed row**, filled or not. An earlier draft hid a row's select once
the row had a value, which made a wrong assignment permanent: re-picking the batch default is a
no-op when no row is empty, and the row's own control was gone. A fuzzy match that lands on the
wrong room has to be undoable on the row it landed on.

### The batch defaults

> **#4795 — the two batch-default selects, and each row's own hall/instructor pair, now group in a
> `.select-row`** (component-canon.md §2 "Select width & row grouping") instead of the page-local
> `.imp-defaults`/`.imp-picks` grid this section used to describe (two different fluid splits, six
> lines apart in the stylesheet — not a shared rule). `.select-row` fixes each select at `--select-w`
> on desktop and stacks full-width below `sm`, same as everywhere else the rule applies; nothing about
> which fields default or when changed.

Two `FlowSelect`s above the rows — **«Зал за замовчуванням»** and **«Викладач за замовчуванням»**.
The hall one is **seeded with the studio's first space** (the manual create form's courtesy, #2825,
made visible rather than implicit); the instructor has no default, because a studio has many
teachers and no first one. Most first imports are one teacher's schedule; without this the surface
asks thirty identical questions.

A default reaches a row in exactly two cases, and the distinction is carried by a **provenance
flag** on the row:

- the row has **nothing** in that field, or
- the row is holding **only a previous default** — so changing the control after the fact moves
  those rows too, instead of being a one-shot that looks like a setting.

It never touches a value the **parser resolved from the table**, a value the **host set on the
row**, or a row whose table **named** something that did not match. The last is the important one:
the parser declined to guess which room «Бамбукова зала» was, and a batch default applied there is
that same guess wearing a different hat.

> The first implementation assigned the studio's first hall inside the row-building step instead.
> That looks equivalent and is not: every unnamed row was then already non-null, so the default
> control matched nothing and **did nothing at all** for the common case — the hall column is
> optional — while the rows it silently pinned had no visible cause.

### The attention note

When some parsed rows are not confirmable, a line sits directly above the dock: «N з M рядків не
буде створено — потребують уваги або не прочитані». It carries **both** counts so no noun has to
agree with a number — Ukrainian «1 рядків» / «3 рядки» is a plural-form problem the copy sidesteps
rather than half-solves.

The dock key reads **«Створити 12»** with the literal count, so pressing it can never mean more than
it says. It is never disabled for unmet rows — only while a save is in flight (#3650), and that
disabled state has to be **painted before the await** or it never reaches the dock at all: the key
is rendered by `FlowDock`, outside this page's tree, so a flag set without a `StateHasChanged` left
it live for the whole call and a second press started a concurrent confirm over the same rows.

## Step 3 — Result

`ConfirmScheduleImportHandler` creates each row **independently**, so the outcome is per-row and
the summary is a count, not a verdict:

- created → the row collapses to its title with a `success-check` marker.
- failed → the row keeps its content and shows the localized **domain** error (a hall deleted
  between parse and confirm, a #3352 overlap between two accepted drafts). The host can go back,
  fix the paste, and re-run — the rows that succeeded are already real classes and are not created
  twice, because a re-run creates from the *new* paste.
- summary: «Створено 12 з 14» — **counted against every row that PARSED**, not against the ones the
  surface attempted. Counting attempts made «Створено 4 з 4» a true sentence about the wrong
  denominator after six rows were skipped for want of an instructor: a clean-looking import that
  silently dropped what the host pasted. The retry line appears only when a row actually failed, and
  the subtitle claims classes are open for booking only when some exist.

**Per-row independence has to hold for every failure, not only the domain's own.**
`ConfirmScheduleImportHandler` caught `InvalidOperationException` alone, so a storage failure on row
7 of 30 escaped the loop with six rows already committed and **no record of which** — the caller
could report only a generic failure, and re-running hit the overlap guard on the rows that had
silently succeeded. It now reports any non-cancellation failure as that row's own
(`schedule.import.row_not_created`). Cancellation still propagates: that is the caller giving up,
not a row failing.

**The import creates DRAFTS and says so** (owner ruling 2026-11-08, D52-M5, #8327; board
`ImportSchedDone`). This paragraph used to say the opposite — classes open at once, so that a batch
of invisible drafts never repeated #3659's defect. The defect was never that they were drafts; it
was that nobody was told. So the Result step now carries the whole telling: the subtitle «створено N
чернеток», the notice «Учні їх ще не бачать. Перевірте розклад і опублікуйте…», the groups
«Пропущено» (a row the create did not make, with «Виправити», which goes back to the review) and
«Чернетки», and the main key **«Опублікувати всі N»**. It opens each draft with the existing
`OpenSlotForBookingHandler`, one command per draft: one that cannot open (a hall taken meanwhile, a
plan quota) stays a draft with its reason beside it and the rest still open. The result is said in
words — «Опубліковано N — учні вже можуть записатися» or «Опубліковано N з M…». After it the key
reads «Готово»; the left key is «У календарі».

**The row sheet** (boards `ImportAsk`, `ImportAskName`; #8327 layer 3). «Виправити» on a skipped row
opens a sheet «Рядок N з M» for the two shapes a pick cannot settle: a cell that did not parse
(one field, named by the parser's error — «Час», «Дата», «Кінець»…; the fix rebuilds that one cell
of the line and re-parses just that line) and a teacher the space does not know («Веде», the name
from the table, «Немає серед викладачів та інструкторів простору»; «Додати» makes them a studio
instructor and every row that named the same person takes it; «Обрати зі списку» picks an existing
one). «Пропустити» sets the row aside — it is no longer a problem and is not created — and the sheet
steps on to the next such row. **A row set aside is never lost (#7433):** it leaves the review's problems, and the Result step lists it under «Пропущено» beside the rows the create did not make, each with «Виправити»; that key takes the row out of «set aside» and opens its sheet again, so a fixed row can be created; «Готово · k з M» counts rows that are ready or set aside. A row that
only lacks a hall or a teacher keeps its two pickers.

## Time zone

The draft's `Date`/`StartTime`/`EndTime` are **studio wall-clock** — the Application layer never
resolves a zone, by design. The page converts each to a true instant with `StudioTime` before
building `CreateScheduleSlotCommand`, the same conversion `CreateSlotPage` performs on a typed
time. Both ends or neither (#3058 → #3750): every time this page *displays* in the review rows is
`ToDisplay`-rendered from the same wall-clock values, so the review shows what will be created.

## Component inventory

`FlowCreatePanel` (title + breadcrumb to «Заняття») · `FlowTextarea` · `FlowUpload` (the .csv
trigger — never a hand-rolled `InputFile`, which re-derives #2487's disabled trap and #2658's
literal-parameter trap, and which `UploadControlGuardTests` refuses) · `FlowSelect` (batch defaults
+ per-row picks) · `FlowIcon` · review rows in the
§4a participant-row idiom (`.imp-row`, scoped `.razor.css`) · the panel's action dock.

**No `FlowDataGrid`, no `FlowAdminList`, no new shared component.** Everything specific to this
surface lives in this page's scoped stylesheet; if a second surface ever needs the review row, that
is when it becomes a component.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | None needed — the paste step is synchronous-ready. Halls/instructors load in `OnParametersSetAsync` (they are needed to *draw* the review step's selects, so they are not deferred). |
| empty data | Not applicable to the paste step. A parse that yielded **zero** rows shows «Нічого не розпізнано» with the format help repeated, not an empty list. |
| partial failure | This is the surface's **normal** state, not an edge case — per-row, see the row-state table. |
| validation failure | Per-row and inline (`--ouchre-ink`), plus the shared message slot for whole-form problems (empty paste, oversized file). Never toast-only. |
| forbidden | The whole panel body swaps for a `flow-state-panel[role=alert]` if tenant resolution fails, as `CreateSlotPage` does — **and the panel publishes no dock key at all** (`OnSave` is null). It used to show a live «Розпізнати» over an access-denied body, calling a method that returned silently. |
| mutation pending | The dock's confirm key is the only thing disabled, and it swaps its label; the rows stay on screen so the host can see what is being created. |
| mutation success | Step 3 in place. No navigation until the host presses «Готово» — the per-row outcome is the confirmation, and navigating away would throw it away. |
| mutation failure | Per-row, localized via `DomainErrorLocalizer`. A whole-call failure keeps the review step intact so nothing has to be re-pasted. |

## Localization

Parse errors are `schedule.import.*` codes. They are added to `DomainErrorCodes.Schedule` and to
**both** `DomainErrorLocalizer` dictionaries — without an entry, `Localize` returns
`"Error: schedule.import.date_unparseable"`, and a raw error code in front of a person is forbidden
(AGENTS.md; the `TryLocalize` doc-comment says the same). Page copy lives in `AdminResource`
(`ImportSchedule.*`), en + uk.

## Verified live (2026-08-23)

Against a real Postgres and the demo `Flow Studio — Київ` tenant, a five-row table pasted, parsed,
picked and confirmed — then read back out of the database, which is what actually settles it:

| Claim | Evidence |
|---|---|
| every input line reaches the screen | 6 lines in (header + 4 data + 1 broken) → **6 rows** rendered |
| the header row is shown, not dropped | row 1 muted, carrying its remedy |
| a named-but-unmatched hall is not guessed | «Зал не знайдено: "Бамбукова зала"» + an empty select; key read **«Створити 2»** |
| a row with no instructor is not created | the hall-less/teacher-less rows counted out until picked; then **«Створити 4»** |
| wall-clock becomes the right instant | 08:00 Kyiv → `2026-09-02 05:00:00+00` in `scheduling.schedule_slots` (+3, summer) |
| price parses to kopecks | `350` → `35000` |
| the import creates drafts, publish opens them | after «Створити»: 3 rows in Draft; after «Опублікувати всі 3»: `status = 1` (BookingOpen) — checked live 2026-11-09 |
| a confirm-time failure is per-row | a re-run of the same table returned «Створено 0 з 4» with `schedule.hall_unavailable` on each row — the #3352 overlap guard firing per row, siblings unaffected |

Screenshots at 390 × 844 and 1440 × 900, both themes, across all three steps.

**Four defects the live run found that the component tests did not**, recorded because each is a
shape that recurs: the dock's confirm label never re-published (fixed in `FlowCreatePanel`); Razor's
whitespace between adjacent expressions rendering as « Напрям , далі» and «4.Виправте»; HTML
collapsing the failed row's **empty** tab column, hiding the very cell that failed (`white-space:
pre-wrap`); and the result subtitle asserting «classes are open for booking» after creating none.

**And ten more a code review found that neither the tests nor the live run did** — all fixed, each
now carrying a regression test, and the substantive ones written up in the sections above: the dead
batch-default hall, the un-correctable row, the result step's wrong denominator, the busy flag that
never reached the dock, per-row independence collapsing on a non-domain exception, the unguarded CSV
read, the dirty-textarea update, CP1251, the forbidden state's live-but-inert key, and a two-column
grid laid over a component that emits **two** root elements. Worth naming the shape they share:
every one of them is a state the happy path never enters, and the live run walked the happy path.

An eleventh was found by the tests themselves, not the review — a Razor comment placed **among a
tag's attributes** is read as an attribute name, compiles clean, and throws on every render. The
sibling create form documents that trap twice; it was re-derived here anyway.

## Discrepancies / backlog

- **`FlowSelect` renders its own `flow-input` chrome** (a bordered, rounded trigger), while §4a's
  canonical mockup draws a select as a flat line-field with a chevron. This surface uses the shipped
  component rather than restyling it, so its selects look like every other select in the app. The
  drift is `FlowSelect`'s, not this page's, and is left where it belongs rather than papered over
  here — this mockup draws the §4a intent, consistent with `FlowCreatePanel/mockup.html`.
- **No `claims.js` entry.** Every promise above needs a *pasted table* before it can be observed, and
  `claims.js`'s shapes are route-scoped. The regression guard is `ImportSchedulePageTests` (11 cases,
  each written against a specific promise in this spec); the live flow is driven by a probe. If the
  claim runner grows a "drive then assert" shape, these belong in it.

- **A second entry point from `/admin/schedule/new`** — the host mid-retype is the person who most
  needs this. Deliberately not added here (see *Entry point*); needs an owner call, not a quiet
  doorway.
- **Header-driven column mapping** — `ParseScheduleImportHandler`'s open question #1. Until it
  exists, the fixed column order has to be *stated* on the surface, which is what the format help
  line does. A host whose spreadsheet has a different column order must rearrange it.
- **No per-row edit.** A row that parsed wrongly is fixed by editing the paste and re-parsing, not
  by editing the row. Per-row editing would make this a thirty-instance create form; if it turns
  out hosts need it, that is its own issue.
- **The skipped-header escape hatch is manual** (go back, add a header line). A
  `TreatFirstRowAsData` flag on `ParseScheduleImportCommand` would make it one press. Not taken:
  it is an Application-layer change for a case the surface already resolves, and #4338's scope is
  the UI.
