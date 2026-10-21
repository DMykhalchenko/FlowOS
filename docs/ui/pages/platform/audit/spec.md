# Audit log — who did what to which subject (`/platform/audit`) — page spec

> **D34 (DEC-306, owner 2026-10-13):** before → after, a mandatory reason, appended only, kept for 2 years.

| field | value |
|---|---|
| **Route** | `/platform/audit` (optional query: `action`, `kind`, `subject`, `studio`, `actor`, `from`, `to`, `skip`, `asof` — the whole filter, page and snapshot, so a view can be linked to and reloaded) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Audit/AuditLogPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see *Required states*. DEC-138 makes the audit log a **Support** read; the graded policies do not exist in code yet, so this page takes the same gate as its siblings and widens with them (*Decisions and open items*) |
| **Archetype** | Tenant-Desktop — a report of flat divided rows. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformAudit.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../users/spec.md`](../users/spec.md)) |
| **Status** | spec-done — #5973 (parent #5961), the read side of ADR-0022 |

## Purpose

ADR-0022 made the operator trail **append-only**: nothing in the product can edit or delete an entry, so a
trail that nothing can *read* is a write-only sink. #5971 built the trail, every existing operator action
writes to it, and the query that reads it (`ListOperatorAuditEntriesQuery`) exists but has no caller. This
page is that caller. It answers one question in one place — **who did what to which subject, when, and
why** — that until now needed hand-written SQL on production.

## Why this is not a feed cell

Same reason as [`/platform/users`](../users/spec.md) and [`/platform/legal`](../legal/spec.md): a feed cell is
a role-scoped cell in the Стрічка ring, the ring is built from **facets**, and `PlatformAdmin` is
authorization, not a facet (#2583, DEC-075). A platform administrator signed in as a Host would see the
platform's operator activity in the **Host's** ring. This page is *about* activity that belongs to no one studio.

## What is NOT here — and why it is a decision, not an omission

- **No edit, no delete, no export.** The trail is append-only (ADR-0022 §1); rows leave only through the
  retention sweep. A key on this page that removed or amended a row would contradict the type it reads.
  Export is a copy of operator-interest data out of the one place that governs it; if it is ever wanted it
  needs its own DEC.
- **No person is resolved for a *subject*.** The trail's whole point is that it holds less personal data than
  what it audits (search terms are stored masked). Showing the email of the person an operator looked up would
  re-create, on this page, exactly what the mask removed. A subject row says *what kind* and *which id*; to see
  the person, an operator uses [`/platform/users`](../users/spec.md), which is itself audited.
- **No live tail, no auto-refresh.** Every load of this page is an audited read (*Audit* below); a page that
  polled would write an entry every few seconds and bury the ones it exists to show.
- **No total count.** The query answers «is there more», not «how many» — a `COUNT(*)` over a table that only
  grows is the cost the design deliberately does not pay. The page says *whether it is complete*, which is the
  claim an operator actually needs (*Paging and truncation*).

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · **line-fields**
(§4a) for the filters · flat divided rows · **dot + text** for nothing but the actor kind — no colour-only
signal. No **Plate**, no card-fills, no filter pills, no Inspector, no table, no action dock.

- **Header** — «Журнал аудиту» + a muted line that states the page's state first («Записи 1–50 · далі є ще» /
  «Записи 51–73 · це всі за цими умовами»).
- **Filter block** — three §4a line-fields under the header, applied by **one** key «Показати»:
  **Дія** (an `OptionPicker`, D47-L1 — a popover with search on a desktop, a sheet on a phone; «Усі дії» first, then every action the trail can hold, by area) · **Обʼєкт** (an `OptionPicker`
  of subject kinds; «Усі») · **Період** (two `FlowDateTimeField` in `DateOnlyMode` — the calendar popup, no native `type="date"`, D47-P1 — «З» and «По», inclusive, in **studio time**).
  **Not applied per change.** Every load is an audited read, so a filter that re-queried on each keystroke or
  selection would write a row per fiddle.
- **Applied line** — present only when a filter is active: «Фільтр: Дія — Призупинено студію · Студія — Yoga
  Flow» and a «Скинути» key. The narrowing that came from a row (below) shows here too, so it can be undone.
- **Rows** — one per entry, newest first (`OccurredAtUtc` desc, `Id` desc as the tiebreak, so two entries of one
  instant never swap between pages).
- **Pager** — «Назад» / «Далі» keys under the list, `skip` in the URL.

### Row anatomy

```
[ Призупинено студію                                        21 вер, 15:42 ]
[ Оператор: olena@example.com · Обʼєкт: Студія · 7c1e9a02 · Студія: Yoga Flow ]
[ Причина: неоплачена підписка, лист від власника                          ]

[ Пошук користувача                                         21 вер, 15:38 ]
[ Оператор: +380 •• ••• 34 21 · Обʼєкт: — · Студія: —                      ]
[ Пошуковий запит: +38067***12                                             ]

[ Автоматично: очищення журналу                             21 вер, 03:00 ]
[ Оператор: Система · Обʼєкт: Журнал аудиту                                ]
```

- **Line 1 — the action, in words.** The stored key (`platform.tenants.suspend`) is mapped to a localized
  phrase. **A key the page has no phrase for renders as the raw key**, never as a blank or a guess: an
  action added to `OperatorAuditActions` and not yet to the page must still be *readable* in the trail, and the
  gap shows itself. The time is studio-local, `d MMM, HH:mm`; the full UTC instant is the `title`.
- **Line 2 — the three facts an operator filters on**, each a **link that narrows the list to it**
  (`?actor=` · `?subject=&kind=` · `?studio=`):
  - **Оператор** — resolved to the operator's email, else their masked phone (last four digits, the same floor
    as `/platform/users`). Two sentinels are words, never an id: **«Система»** for the retention sweep
    (`OperatorAuditEntry.SystemActor`) and, for an actor recorded only as a string, that **string as recorded**
    with «(до журналу)» after it — a migrated `AdminAuditLog` row or a studio-Host/provisioning write
    (ADR-0022 implementation notes 1–2). An account that no longer resolves shows a short id, so the row is
    never anonymous.
  - **Обʼєкт** — the subject *kind* in words and, when there is one, its id **shortened to the first eight
    hex characters** in the mono face, the full id in `title` and in the link. page-canon forbids a raw GUID in
    running text; an audit row is the one place an identifier is the content, and eight characters is what a
    log join needs. «—» for a search that resolved to no subject.
  - **Студія** — the studio's **name**, else «—». A studio that cannot be resolved (deleted since) shows its
    short id: the entry outlives the studio (`SubjectStudioId` is a reference, not a scope).
- **Line 3 — the reason, when there is one** («Причина: …»), and for a search, **«Пошуковий запит: …»** — the
  term exactly as stored, i.e. **already masked**; this page cannot show more than the trail holds.
- **Wraps, never truncates.** The facts line is the row's whole point (the `/platform/users` rule).

## Paging and truncation

- Fifty rows a page (`ListOperatorAuditEntriesQuery.DefaultPageSize`).
- **A truncated list says so.** The query fetches one row more than it returns; that extra row, not a second
  count, is what says «there is more». When it exists the header line and the pager both say so («далі є
  ще»); when it does not, the header says the list is **complete for these conditions** («це всі за цими
  умовами»). A page that silently ends reads as «that is all of it» (AGENTS.md → *Evidence*: a display limit is
  not a result). «Назад» is absent on the first page and «Далі» absent when nothing follows.
- A `skip` past the end shows the empty state for that page **and** the «Назад» key, not a dead end.
- **Paging is anchored to a snapshot.** Every load writes its own view entry at the *top* of a newest-first
  log (*Audit* below), so an offset alone drifts: turning the page inserts a row, and the previous page's last
  row reappears at the top of the next — on every turn, not only under concurrent activity (found in review of
  #5973, and pinned by a test that first shows the repeat happening without the anchor). The first page's result
  carries the instant it was read at, and the «Далі»/«Назад» links carry it back as `asof` (UTC ticks), so a
  later page reads **the same list** — the first page's own view entry is inside it, everything written after
  is not. **Narrowing, clearing or applying a filter is a new list** and takes a fresh snapshot: those links
  drop `asof`. The page states no total.

## Audit — viewing the log is itself audited

`ListOperatorAuditEntriesHandler` writes a `platform.audit.view` entry (`SubjectKind = AuditLog`) **before it
reads a row**, from its own scope; if that insert fails, no data is returned (ADR-0022 §1, *fail closed*).
Consequences the page states rather than hides:

- **One entry per load — and a page or filter change is a load.** The page does not batch or skip them: a
  paging click is an operator reading a different slice of other operators' activity.
- **A refused write is an error, never an empty list.** «Не вдалося записати перегляд — журнал не показано.»
  is its own message, distinct from a read failure, so an operator can tell «the log is empty» from «the log
  refused to be read unaudited».
- **A standing line under the filters** — «Перегляд цього журналу теж записується в нього. Записи
  зберігаються 24 місяці.» — because an operator who did not know the page audits its reader would be
  surprised by their own row.
- **The prerender trap** (measured on #5879: two audited rows per load, the spec said one). Blazor prerenders,
  so `OnInitializedAsync` runs twice. Data is therefore read in `OnAfterRenderAsync(firstRender)` **and not
  before**, and a filter/page change reads exactly once.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8 — and, specific to this page:

- **loading** — a skeleton of three rows; the header and the filter block are already there, so nothing shifts.
- **empty, filtered** — «За цими умовами записів немає» with «Скинути». Not an error, and not «журнал
  порожній»: it says the *conditions* matched nothing.
- **empty, unfiltered** — not reachable in practice (the view entry the handler writes first is itself a row),
  but rendered as «Записів ще немає» rather than a blank, so the page never draws nothing.
- **error** — the read failed: says so, with «Повторити». It must **not** render as «записів немає»: a failed
  read is not an empty result (AGENTS.md → *Evidence*, *Unknown is not a claim*).
- **audit failed** — the fail-closed refusal above.
- **permission-denied** — a signed-in Host reaching the route. Says the platform, not the studio, owns this
  surface; links back to `/me/feed`. The policy is evaluated in-page through `IPlatformAdminGate` →
  `IClientPermissionCheck` (the reasons and mechanism of [`../privacy-requests/spec.md`](../privacy-requests/spec.md)
  → *Required states*), **before any data call** — a refused caller costs no query and writes no entry.
- **invalid filter input** — a `from` later than `to`, or an unparseable `subject`/`studio`/`actor` id in the
  URL: an inline message on the filter block, the list unchanged. Never a silent drop of the bad condition,
  which would show a *wider* list than the operator asked for and read as the narrow one.

## Behaviour

- **Data** — one query, `ListOperatorAuditEntriesQuery(OperatorContext, OperatorAuditFilter, Skip, Take)`,
  filters **actor · action · subject (kind + id) · studio · period** (ADR-0022; #5971). No write except the
  view entry above.
- **Client** — `IOperatorAuditAdminClient`, a Web-layer client that resolves the handler, the operator reader
  and the tenant reader **per call from a fresh `IServiceScopeFactory` child scope** (ADR-0014,
  `WebClientScopeIsolationGuardTests`) — the audit write and the two name look-ups sit on different
  `DbContext`s. It is separate from any person-facing client (the `PrivacyRequestAdminClient` precedent).
- **Names are a decoration, never a dependency.** Operator and studio names are looked up for the page's
  distinct ids *after* the rows are read; a failed look-up degrades to the short id and does not fail the page.
  The rows are the evidence; the names help read them.
- **Period** — dates are **studio-local**: «З» is the start of that day, «По» is inclusive, sent as the
  exclusive start of the next day (the repository's `<`), via `StudioTime`.
- **Responsive** — one column at every width. Filters stack under 640px; every control ≥44px, 16px body text.
  A row's facts wrap. ≥ tablet the three filters sit on one line.

## Decisions and open items

**Decided in ADR-0022 / DEC-138 (not reopened here):** the trail's shape, append-only, the view being
audited, retention 24 months, and that reading the trail is a Support-level read.

**Open — the gate is Admin+ today, and DEC-138 says Support.** The role model's policies (`Support` ⊂
`Operator` ⊂ `Admin` ⊂ `Owner`) are not in code: `SupportAdmin` is granted and checked nowhere, and every
`/platform` page is gated by `platform.admin`. This page follows its siblings so that nothing narrows or widens
alone; the widening is the DEC-138 implementation's, on all five pages plus this one. DEC-138's own
*Next Action* also holds that Support is granted to no one **until this trail is live** — a page that makes the
trail readable is part of what that condition needs.
`platform.operations.read`, named in ADR-0022's *Consequences*, is DEC-138 item 7's «not adopted».

**Follow-ups this page does not do**, so a later reader does not mistake them for oversights:
folding `PlatformAdminLookupAudit` into the trail (ADR-0022 note 7) · a per-entry detail view (nothing in an
entry is longer than a row) · export.

## Discrepancies / backlog

- **The filter's action list is not written a second time** — `AuditActionCatalog` reads it off the
  constants of `OperatorAuditActions` itself, so the filter offers exactly what an action can *write*. Only the
  **phrases** are hand-written (localized resources `Audit.Action.<key>`), and a test pins them: every constant
  has a phrase in **each** language's own resource set (not the fallback), so a new action cannot ship
  unreadable-by-name. A key with no phrase still renders — as itself.
- **`FlowAccountMenu`** needs **no** entry: it carries one «Платформа» row (`pages/platform/home/spec.md`), and
  this page is reached from that page's «Розділи» list — «Журнал аудиту», added with this implementation.
