# Conversion lead queue (`/platform/conversion-leads`) — page spec

> **D37 (DEC-323, owner 2026-10-13):** states and steps, cities of 90 days, a contact only for open leads, the contact key is audited.

| field | value |
|---|---|
| **Route** | `/platform/conversion-leads` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Conversion/ConversionLeadsPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see *Required states* |
| **Archetype** | Tenant-Desktop — a work queue, flat divided rows. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformLeads.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../privacy-requests/spec.md`](../privacy-requests/spec.md)) |
| **Status** | spec-done |

## Purpose

A `ConversionLead` is a public, unauthenticated visitor's contact — someone in a city where FlowOS has no
studio yet, captured by the locale-density conversion form (#2635). Until #4076 the aggregate carried no
state at all: no status, no way to say "we got in touch," no screen. The only trace an operator ever saw
was one arrival email, so a lead who never got a reply was a real loss with nothing to catch it (ruling on
#3922). This page is the terminal state's other half — a place an operator marks a lead answered or
dismissed, so the row stops reading as open work.

**Until #5982 a resolved lead was findable nowhere** — the row simply left the list, which answers "is
this still open work" but not "did we already write to this person," the question an operator asks after
a duplicate submission or a follow-up email. The **status filter** below is that answer: unanswered stays
the default and the only state with actions, and switching to Відповіли/Пропущено is a read-only history
lookup, not a second queue to work.

**No re-alert sweep exists yet, and that is a deliberate ruling, not an oversight** (#4076 DoD). A privacy
request is bound to a GDPR deadline; a conversion lead is not, and pushing every unanswered lead onto the
same six-hourly cadence as a legal obligation would be inventing urgency the product has no evidence for.
If a sweep is added later it reuses `PlatformAdminAlerter` and the #3915 correlation-window shape — not a
second mechanism — and picks its own cadence rather than inheriting the privacy queue's.

## Why this is not a feed cell

Same reasoning as its sibling [`/platform/privacy-requests`](../privacy-requests/spec.md): `PlatformAdmin`
is authorization, not a facet, so there is no shell in the Стрічка ring to put this cell in (DEC-075).

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · a
**segmented status control** — `FlowSegmented` (`Components/Shared/FlowSegmented.razor`,
TRC-UI-CONTROLS-001; the state-as-moving-line default treatment, not `Filled`, which is the §4a
form-field variant), reused here as read-only navigation rather than a form field — · flat divided rows ·
two plain action
keys per row on the unanswered filter only (no **Form** — unlike the privacy queue's resolve step, neither
action here takes free text). No **Plate**, no card-fills, no filter *pills* (a pill-per-value toggle set
is a different control), no Inspector, no table.

- **Header** — «Ліди» + a muted count line scoped to the active filter: «N неопрацьованих» ·
  «N відповіли» · «N пропущено».
- **Status filter — segmented, three options, single-select: Неопрацьовані (default) · Відповіли ·
  Пропущено.** Not a multi-toggle filter-pill row (there is nothing to combine — a lead is in exactly one
  of the three states) and not two always-visible sections like the privacy queue's «Відкриті»/«Закриті»:
  a resolved lead is history an operator occasionally checks, not standing work competing for the same
  screen space as the open queue, so it stays a deliberate switch rather than permanent scroll weight.
  Switching filter re-queries; it does not client-side filter an already-loaded list (see *Behaviour*).
- **One section per filter.** Unanswered has no legal deadline to audit against (see *Purpose*), so there
  is still no overdue treatment and no compliance reasoning tying the three views together — they are
  three independent bounded lists, not open/closed halves of one obligation.
- **Flat divided rows**, hairline `--line` divider, no card border, no `flow-panel`.
- **Age line** — «3 дні» since submission on the unanswered filter. The two resolved filters show a
  resolution line instead (below) — age-since-submission stops being the operative fact once a lead is
  closed.

### The list by the board — layer 3/3 of #7575 (DEC-312, DEC-323)

Board `canvas/PlatformLeads.html`. The rows below were written before the board; where they differ, the board wins and this section says how.

- **Header:** the eyebrow «Звʼязок» above the title «Ліди» (32 px), the count line, the segmented filter, then the search pill «Назва, місто» — it narrows the list already loaded by a name or a city and does not re-query.
- **Four columns** from 640 px (`1.4fr .9fr .6fr 1fr`, a column header row): **Хто · де** — the space's name, and under it «власник / викладач / учень хоче простір · Місто» (`ConversionLead.SpaceName` and `Role`); **Контакт** — «телефон» or «Telegram» and the **mask** under it (`••• 54 10`, `@k•••a`); **Коли** — «сьогодні», «вчора», «8 жовт.», or the month's name from 90 days; **Стан** — a dot and «нова / звʼязалися / показали запис / простір створено / не зараз».
- **Narrow (< 640 px):** two lines — who · state, contact · when — the same four facts; the board draws the desktop only, so the phone layout is this stacking of the same cells, nothing new.
- **The full contact is never in the list** (the key «Показати контакт» and its audit entry are #7588). A lead from the earlier form has no role and no mask: its row shows its city and practice, «e-mail» and the address, as before.
- **The footnote** under the list is the board's: the contact is kept only for open applications and closed ones are anonymised.
- **Until #7588's second layer** the unanswered filter keeps the two plain keys under each row; the chips «Нові / У роботі / Створено / Не зараз», the lead panel with its steps, the key and «Заявки за містами · 90 днів» replace the segmented filter and the keys there.

### Row anatomy

**Unanswered (default filter) — unchanged from #4076:**

```
[ Оксана Ковальчук · Львів · йога        3 дні   oksana@example.com   Відповіли  Пропустити ]
[ Ігор Бондар · Одеса                    9 днів  (без дисципліни)     igor@example.com  …    ]
```

**Відповіли / Пропущено (#5982) — no actions, a resolution line replaces the age line:**

```
[ Оксана Ковальчук · Львів · йога                oksana@example.com                          ]
[ Відповіли: Даніло · 3 вересня                                                               ]
```

- **Name + city (+ discipline if given)** on the first line — what an operator needs to judge the lead
  before opening their inbox. Discipline is omitted when the lead didn't give one, not shown as an empty
  field.
- **Email is load-bearing**, same rule as the privacy queue's subject line — it is the one thing that
  says who to write back to. Never truncated; wraps under 640px.
- **Two row-level actions, not a form, on the unanswered filter.** «Відповіли» (primary) and
  «Пропустити» (secondary) act immediately — there is no note field, unlike the privacy queue's
  rejection reason, because neither action here owes the lead an explanation the way refusing a GDPR
  request does. A confirmation the operator can undo by mistake is the wrong trade for a two-key row;
  there is nothing to type.
- **A resolved row offers no action.** `ConversionLead.Resolve` refuses a second resolution
  (`conversion.lead_already_resolved`) exactly like `PrivacyRequest`, so offering one here would be an
  action that always fails — same reasoning as the privacy queue's terminal-row rule.
- **Resolution line — who and when, not a free-text note.** «Відповіли: Даніло · 3 вересня» /
  «Пропустили: Даніло · 3 вересня», sourced from `ResolvedBy`/`ResolvedAtUtc`. The plural past tense
  matches the row actions above it (`ConversionLeadQueue.Answered`/`Dismiss`) precisely because Ukrainian
  plural past does not inflect for the operator's gender — the same reason those two buttons already use
  it. There is still no note on dismiss (see *Discrepancies*) — this line states the fact of resolution,
  not a reason for it.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8.

- **empty** — no lead in the active filter's status. On the default (unanswered) filter this is the
  *good* state: «Немає неопрацьованих лідів», no call to action. On Відповіли/Пропущено it is a neutral
  fact, not a good/bad state — «Ще немає лідів у цьому стані».
- **permission-denied** — a signed-in Host reaching the route. Same reasoning and same back-link as
  `/platform/privacy-requests`: the platform, not the studio, owns these leads (a lead names no tenant —
  `ConversionLead` is deliberately actor-less and tenant-less, see the aggregate's own comment).

  Same router reasoning as the privacy queue: `[Authorize]` + an in-page
  `IPlatformAdminGate` check in `OnInitializedAsync`, not a route-level policy — a failing
  `[Authorize(Policy = …)]` would fall through to `/error/403` before this state could render.

## Behaviour

- **Data** — `GetConversionLeadsByStatusQuery(status)`, one query parameterized by the active filter's
  `ConversionLeadStatus`, replacing the #4076 unanswered-only `GetUnansweredConversionLeadsQuery` (that
  query is retired, not kept alongside — one query, one filter, is the whole read surface). One page, no
  pagination, bounded at 200 per status — a public form is rare enough that this is the whole surface at
  any given filter (mirrors the privacy queue's bound).
- **Ordering** — unanswered stays oldest-first (a visitor waiting longest is worked first, unchanged from
  #4076). Відповіли/Пропущено sort **newest-resolved-first** — history is read backwards from "what did
  we just do," the opposite question from the open queue's "what's waited longest."
- **Responsive** — one column at every width; the email drops to its own line under 640px. Actions are
  ≥44px hit areas.
- **Switching filter** re-fetches (a fresh `GetConversionLeadsByStatusQuery` call), it does not filter an
  already-loaded unanswered list client-side — the three lists are bounded independently and none of them
  is a superset of another.
- **After acting on the unanswered filter**, the row leaves *that* list — it does not animate into the
  Відповіли/Пропущено view; an operator who wants to see it moves the filter there themselves. No toast:
  the row disappearing *is* the feedback, and it is where the operator is already looking (unchanged from
  #4076).

## States, steps, the contact key (#7588, DEC-323)

**Domain and application — built (layer 1/2).** The page layer (layer 2/2) wires the board `PlatformLeads` onto it.

- **Five states**, `ConversionLeadStatus`: `Unanswered` «нова», `Answered` «звʼязалися», `BookingShown` «показали запис»,
  `SpaceCreated` «простір створено», `Dismissed` «не зараз». The first three are **open**, the last two **closed**. The board's
  chips are sets: **Нові** = Unanswered · **У роботі** = Answered + BookingShown · **Створено** = SpaceCreated · **Не зараз** =
  Dismissed (`GetConversionLeadsInStatesQuery`; open sets oldest-submitted first, closed ones newest-resolved first).
  `Answered` used to be terminal («Відповіли»): an old row in it now reads as «звʼязалися», answered and not closed.
- **Steps in the panel**, in order, none skipped: Заявка → Звʼязалися (`Answer`) → Перенесли розклад (`MarkScheduleMoved`, a mark
  on `Answered`, recorded once, optional — a booking may follow without it) → Показали запис і оплату (`ShowBooking`) → Простір
  створено (`CloseWithSpace`). «Не зараз» (`Dismiss`) is allowed from any open state. A closed lead refuses every step
  (`conversion.lead_already_resolved`); a step out of order is `conversion.lead_step_out_of_order`. Every step writes one operator
  audit entry (`platform.conversion_leads.*`).
- **The contact is not in the list.** `ConversionLeadQueueItem.MaskedContact` is `••• 54 10` for a phone, `@k•••a` for a handle;
  null for a closed lead and for a lead from the earlier form. **«Показати контакт»** is `RevealConversionLeadContactHandler`: it
  returns the full value **and** writes `platform.conversion_leads.reveal_contact` in the same save, so it is never shown without
  the record of who looked; it refuses a closed lead (`conversion.contact_not_kept`).
- **A closed lead holds no contact.** Closing — `SpaceCreated` or `Dismissed` — clears `Contact` in the same change; the migration
  `ConversionLeadSteps` blanks it on leads already `Dismissed` before this change. There is **no term**: the owner chose
  «обезличивать сразу при закрытии» on 2026-10-26 (DEC-323 left the term to #1411, an open legal consult with none); a term, if
  one arrives, is a new decision.
- **«Заявки за містами · 90 днів»** is `GetConversionLeadCitiesQuery`: every application of the last 90 days, whatever its state,
  grouped on `lower(city)` (so «Київ» and «київ» are one), most first, at most 20.
- The e-mail of a lead from the earlier form is **not** touched by the anonymising — DEC-323 names the contact.

## Discrepancies / backlog

- **No re-alert sweep** (see *Purpose*) — the DoD-required ruling, not a gap awaiting a fix.
- **No note on dismiss.** If a future need arises to record *why* a lead was skipped, that is a new
  decision, not an oversight here — see the row-action reasoning above.
- ~~`ResolvedBy` is still the operator's identity name, not a `PlatformActorId`~~ — **fixed by #6022**,
  in scope, alongside the same defect on the feedback queue. `ConversionLead.ResolvedBy` is now
  `PlatformActorId?`; `ConversionLeadAdminClient` resolves it to an email or masked phone via
  `IPersonAccountReader` for this page's resolution line (falling back to a short id when the account
  cannot be resolved), the same pattern `OperatorAuditAdminClient` already uses for the audit log.
