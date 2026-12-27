# CRM client roster (`/admin/crm`) — page spec

Board: `canvas/Students.html`, `canvas/StudentCard.html`, `canvas/StudentCardNoContact.html`, `canvas/ImportClients.html`, `canvas/DeskStudents.html`, `canvas/DeskMyStudents.html`, `canvas/DeskPeopleMap.html`, `canvas/MyStudents.html`, `canvas/MyStudentsEmpty.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **«Учні» on the desktop — the segments and the origin, as the owner settled them (chat, 2026-10-22, to the holder of #8286).**
> - **Segments (D27-K5, D27-S3), disjoint, counted from the FIRST visit with one threshold constant, 30 days:** *Нові* — the first visit not earlier than 30 days ago; *Ходять* — at least one visit in the last 30 days and not new; *Зникли* — the last visit more than 30 days ago. «Нові» is NOT «the relationship began in the last 30 days». The «нова» mark on a row is this segment itself (#13067): the mark and the count never follow two rules. A row whose state word is «чекає N ₴», «Запросити» or «закінчується» shows that word instead, so fewer marks than the count is possible, never more.
> - **Two rules the owner added when settling it:** a **deactivated** client is in no segment — only in «Усі»; a person in the list who has **never visited** is also only in «Усі».
> - **«Звідки» for the existing rows is derived from FACTS only, no guessing** (the list of origins: D27-S1): a linked actor and a booking → «запис»; a membership purchased with no booking → «абонемент»; created through `CreateClientCommand` → «вручну» (only if the log keeps that — otherwise not derived); everything else stays EMPTY: no chip in the row, only the date in «Звідки в списку». The rule and the number of rows left empty go into the PR of the migration.
> - **«Ходить з …»** is from the first visit (the same source as the segments); for a person with no visits it reads «у списку з <date>», the start of the relationship.
> - **Built in steps (#8286):** step 1 — the title «Учні» with the space's plate, «+ Додати учня» at the top right, no «Період», and the table with ONLY the columns that have data («Учень», «Стан»: «Запросити» for a person with no account); the columns «Звідки», «Останнє», «Відв.», the segments and the chips are not drawn until their readers exist.
> - **Step 3 (#8286) — «Звідки» in the table:** the column (92 px, a chip per row: запис · гість · вручну · абонемент · ведучий за телефоном) is drawn on the desktop once at least one row of the list has an origin; a row whose origin is unknown has an empty cell — no chip, never a guess. The phone (`Students`) draws no origin. «імпорт» appears with D27-S4 (the import is not built). Still not drawn after step 3: «Останнє», «Відв.», the segments, the chips of the filter row.
> - **Step 4 (#8286) — «Останнє» and «Відв.» in the table (the visits):** both columns (112 px and 44 px, right-aligned, between «Звідки» and the state) are drawn on the desktop once at least one row of the list has a visit; a person who has never visited has EMPTY cells — no zero. «Останнє» reads «сьогодні», «вчора», then «пт, 9 жовт.» by the STUDIO's calendar day (a visit of another year carries its year). **A visit is a part of a SEALED occurrence of this space in which the person was Present as a Student** — the student's own tally counts the same occurrences, but a visit here also needs a start to be dated, so one whose slot Scheduling cannot resolve (deleted, a draft with no time, another tenant's) is NOT counted — the two can differ by exactly those. **Its time is the slot's start AFTER any move** (not when the booking was made or the part was marked). A person is found by BOTH subjects they can be recorded under: the platform account they are linked to, and DEC-057's tenant-local surrogate keyed by their client id (a walk-in, an anonymous visitor); a class recorded under both counts once. The read is `GetStudentVisitsInTenantQuery` (Attendance) joined with the slot starts (Scheduling) in `ClientVisitsClient`; a failed read drops only the two columns, never the people. **The legacy `attendance_records` table is NOT read:** frozen read-only since #5767 (DEC-145), 0 rows on staging (measured 2026-10-23, #8286 comment) — production is not measured, and a non-zero count there reopens a union without double counting. Not drawn yet: the segments «Ходять · Нові · Зникли · Усі» (D27-K5) and «Ходить з …», next step.

> - **Layer 7c (#8286) — the segments are a strip of text tabs (board DeskStudents):** under the title «Учні», from 1024 px, «Ходять 64 · Нові 9 · Зникли 5 · Усі 142» — the active tab in ink with a 2px olive line, the others quiet, each with the count of the whole roster (a zero is shown: «Ходять 0» is an answer). It is the sub-view axis itself, not a second control (`FlowFeedGroupBar`, one state, two faces): below 1024 px the strip is not drawn and the same axis is the three numerals of layer 8; the filter's «Вид» is a third face of it and is not drawn on this cell at any width.
> - **The section row (#13596, board DeskStudents):** from 768 px the space's section row (`SpaceSectionNav`, «Учні» current) stands in the head in place of the title «Учні», which stays for a screen reader; below 768 px the title is drawn and there is no row.
>
> - **Layer 8 (#8286) — the phone by `Students` / `StudentCard` / `StudentCardNoContact`:** below 1024 px the segments are three numerals under the title — «Ходять · Нові · Зникли», each its count in the Cormorant numeral («Нові» olive, «Зникли» terracotta) — and pressing one opens that segment, pressing the open one returns to the whole roster. Below 768 px the table is replaced by the board's list: on the whole roster with no search or narrowing, **«Давно не були»** (the people of «Зникли», the days since their last visit in terracotta, «Написати» beside each — only for a person with an account, D24-K3; the key opens the same conversation as the card's) and then **«Усі · за останнім візитом»** (avatar, name with «нова» / «Запросити», the marks **А** — a membership, terracotta when it ends soon — and **₴** — a payment is awaited, and the last visit at the right: «сьогодні», «вчора», «N дні», then the date). A person is in ONE block, so the count under a title is the rows below it; an open segment is one list titled with its name; a person who never came is last. «Нові · жовтень» on the board is drawn as «Нові»: the owner's rule counts from the first visit within 30 days, not from the calendar month. The card keeps its sheet; on the phone its name is 26, a row key is 92 and the value one 15 px line («8 занять · залишилось 2 · до 30 жовт.»), «Написати» is as wide as the column. **Not drawn, by the rule «no reader → the part stays out»:** «Подзвонити», «телефон розкрито» / «контакт не розкрито» (DEC-153, the disclosure model of a space's client is not built), the arrows of the rows (none of them has a place to go) and the card as a whole page (it stays a sheet, §6b).
>
> **D27 (DEC-276, DEC-277, owner 2026-10-13):** the list shows the source tag «Звідки» and the segments Нові · Ходять · Зникли by attendance (30 days); a person without an account has a dashed avatar and «Запросити»; students of a renter's slot are not here.

> **D25 (DEC-271, DEC-272, owner 2026-10-13):** the student card has «Написати», «Подзвонити» only with a disclosed phone (no `mailto:`), five rows, the note (owner and administrators), «Записати»; the word «борг» is replaced by «чекає N ₴».

> **D15 (DEC-216, owner 2026-10-12):** in a space the working list of clients is the section **«Учні»** (outside the tabs): «Ходять · Нові · Зникли», «Давно не були» + «Написати», «Усі · за останнім візитом», filter Стан · Абонемент. It replaces «Люди / Контакти» for a space (DEC-188 B9, DEC-193 G3 in part); staff and access stay in Налаштування → Доступи. **Not yet in code.**

| field | value |
|---|---|
| **Route** | `/admin/crm` — **a redirect, not a screen**. `/admin/crm/{ClientId}` redirects too, carrying `?client=` so the deep link still opens that client's card. The create form (`/admin/crm/new`) is unchanged (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Crm/ClientListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=clients`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Клієнти» · page-canon §6 |
| **Status** | **retired as a screen (#2540 + #2613, epic #2473)** — the thirteenth surface folded, in two pieces of work. |

## The fold that had to wait for the domain to grow a clock

The retired screen showed **nothing until you typed a search**. To ask who your clients were, you had to already know one — the «Load» smell at its purest: a roster you *interrogate* instead of *read*.

It stayed that way not out of neglect, and this is the part worth keeping on the record. A `Client` carried Id, names, contacts, status, a private note, GDPR flags and a linked actor — and **no time at all**. The only timestamp on the aggregate was `GdprConsentAt`, which is about a *permission*, not about a *relationship*. So:

- **the platform whose entire subject is earned relationships could not say when one had begun**;
- the roster had **no axis to project onto**, so a feed cell over it could only have been an unbounded drum of thousands of rows (the thing this epic forbids) or a cell that shows nothing until you search (the thing it replaces);
- and «Нові учні» had to infer *new* from **other modules' events** rather than read it off the client itself.

#2540 recorded exactly this and concluded — correctly at the time — that `/admin/crm` **could not honestly fold**, and that the real fix was in the domain, not the UI.

`Client.RelationshipStartedAt` (#2542) is that axis. With it the fold is not merely possible but obvious: the cell answers the studio's real question — **who joined, and when**.

## Why the fold took two pieces of work — and how that was found

The fold was written end-to-end, the screen replaced by a redirect, and every test stayed green. Then the row was opened **against a live database**, and it went nowhere.

`/admin/crm/{ClientId}` is **not a page**. It is itself a redirect — into `/admin/crm?id={ClientId}`, the **inspector on the list screen**. The client card has never had a home of its own. So retiring the list did not move the card; it **deleted** it, and the shiny new cell led to a door with nothing behind it.

Nothing in the markup, the tests or the canon could have said so. Only running it did — the same lesson as #2520 and #2601, arriving from a third direction.

So #2540 shipped the **cell** and kept the **screen**, and **#2613** gave the card its own home — `ClientDetail`, a sheet on the cell — after which the screen could finally go. The rule this leaves behind: **a fold that removes a list must first give the detail somewhere to live.**

`ClientDetail`'s dock keys are read from the **aggregate's own guards**, not copied from the inspector (the #2520 mistake): `UpdateProfile`/`SetNote` throw on an **erased** client, and `Inactivate` throws on a **blocked** one and no-ops on one already inactive — so the edit key is absent for an erased client and the inactivate key appears only while the client is Active. *Not Active* is not the same as *Inactive*; Blocked is a real status, and offering the key there would be offering a refusal.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| search, then see rows | **the drum**: who joined, **newest first**, over a **one-year backward window** (§6's date-window law — a span, never an unbounded list, never a «Load» button). A relationship *began*: it is always behind «зараз», so the cell has no forward half. |
| the search box as a **gate** | the feed's own **search**, which filters what is *already on screen* rather than deciding whether anything appears at all. |
| open a client | the row opens **`ClientDetail`**, a **sheet** on the cell (§6b: one detail per feed-item kind) — carrying every action the inspector had: the private note, edit, inactivate, and the membership hand-off (a form, so it stays a route — §4a). The old deep link `/admin/crm/{ClientId}` redirects into it via `?client=`, so no bookmark breaks. |
| «New client» | a **group-level trigger** on the cell (`AllowsCreate: true` → `/admin/crm/new`). A roster is the one management list where *add one* is an everyday next-move: a walk-in signs up at the desk. |

## Rows

Essence = the **person**. Context = where the relationship **stands** (active / inactive) — status **marks** the row, it never decides which rows exist. Time = `RelationshipStartedAt`.

A **GDPR-erased** client keeps its row: the relationship existed, and that fact is not erased by erasing the person's data. The name is not this surface's secret to keep — `Client.Erase` already overwrote it in the aggregate — so the row renders that fact as a sentence a human reads («Дані видалено») rather than as the raw `[erased]` placeholder that leaked out of a database.

## Discrepancies / backlog

- **Older relationships are outside the span, not lost.** A studio wanting a client who joined two years ago reaches them through the client card's own routes or search; the cell deliberately does not grow an unbounded tail. If "give me every client ever" turns out to be a real operator question rather than an assumed one, it needs its own answer — recorded here rather than quietly solved with a bigger number.
- **Bulk operations** (the selection-mode toggle the epic sketched) are **not** part of this fold: nothing in the retired screen offered them, and inventing them here would be adding a feature under cover of a refactor.
