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

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · a **search pill** · four
**chips** (a set of states each) · flat divided rows that select a lead · the **lead panel** (the board's glass desktop
panel, D52-L2) with its steps and two keys. No card-fills, no table, no filter pills that combine, no Inspector.

- **Header** — the eyebrow «Звʼязок» and the title «Ліди» (32 px). There is no count line: the counts live on the chips.
- **Chips, single-select: Нові · У роботі · Створено · Не зараз** (`PlatformLeads`). A chip is a set of states, not a state
  (below). Нові, У роботі and Створено carry the count of their set; Не зараз, the archive of closed leads, carries none, as
  the board draws it. **Every chip is loaded together** (four `GetByStatesAsync` reads and the cities), so the counts are real
  and a switch is not a re-query; the search pill narrows the active chip's loaded list. A chip whose set reached the bound of 200 reads «200+», not a count it
  cannot vouch for; a reload that fails part-way leaves every set as it was.
- **Flat divided rows**, hairline `--line` divider, no card border. A row is a button: it selects the lead the panel shows.
- **The panel** — at ≥1024 px beside the list, always on, showing the picked lead or else the first row (as the board draws it).
  Below 1100 px the board draws nothing, so the panel is **master–detail**: picking a row replaces the list with the panel
  and a «До лідів» back control top-left; nothing opens by itself on a phone.

### The list by the board — layer 3/3 of #7575 (DEC-312, DEC-323)

Board `canvas/PlatformLeads.html`. The rows below were written before the board; where they differ, the board wins and this section says how.

- **Header:** the eyebrow «Звʼязок» above the title «Ліди» (32 px), then the search pill «Назва, місто» — it narrows the list already loaded by a name or a city and does not re-query — and the chips.
- **Four columns** from 640 px (`1.4fr .9fr .6fr 1fr`, a column header row): **Хто · де** — the space's name, and under it «власник / викладач / учень хоче простір · Місто» (`ConversionLead.SpaceName` and `Role`); **Контакт** — «телефон» or «Telegram» and the **mask** under it (`••• 54 10`, `@k•••a`); **Коли** — «сьогодні», «вчора», «8 жовт.», or the month's name from 90 days; **Стан** — a dot and «нова / звʼязалися / показали запис / простір створено / не зараз».
- **Narrow (< 640 px):** two lines — who · state, contact · when — the same four facts; the board draws the desktop only, so the phone layout is this stacking of the same cells, nothing new.
- **The full contact is never in the list** (the key «Показати контакт» and its audit entry are in the panel). A lead from the earlier form has no role and no mask: its row shows its city and practice, «e-mail» and the address, as before.
- **The footnote** under the list is the board's: the contact is kept only for open applications and closed ones are anonymised.

### Row anatomy — retired (#7588 layer 2/2)

The #4076 / #5982 rows (the age line, the resolution line «Відповіли: …», the two keys «Відповіли» and «Пропустити» under each
row, the segmented Неопрацьовані / Відповіли / Пропущено) are replaced by the list and the panel above. **Who closed a lead
and when is no longer in the list** — the board draws none; it stays in the audit log (`platform.conversion_leads.*`).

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

- **Data** — `GetConversionLeadsInStatesQuery` per chip (the four sets above) and `GetConversionLeadCitiesQuery`; each set is
  bounded at 200. The cities are a decoration: a failed read leaves the list and drops the line.
- **Ordering** — open sets oldest-submitted first (a visitor waiting longest is worked first); closed ones newest-resolved first.
- **Acting on a lead** — a step is a row of the panel and is **offered only where the domain would accept it**, so it never leads to
  `conversion.lead_step_out_of_order`: «Звʼязалися» on a new lead; «Перенесли розклад» and «Показали запис і оплату» on an
  answered one (the schedule mark once, optional); «Простір створено» on a lead with the booking shown. «Не зараз» is allowed
  from any open state. A closed lead offers nothing and the panel says why. **After a step the lead goes where its new state is
  and the panel stays on it**, so the operator walks the steps without hunting for the row. There is no toast and no confirmation:
  the row moving is the feedback (the board draws neither).
- **«Показати контакт»** is enabled for an open lead that kept a contact; it asks `RevealConversionLeadContactHandler` (the audit
  entry is written in the same save) and shows the full value **in the panel only, for that lead only**, in the place of the
  mask; picking another row, switching a chip or any reload hides it. A lead from the earlier form shows its address already and
  has no key.
- **The clock in the panel's eyebrow** («сьогодні 11:20») is in the platform's zone, `Tenant.DefaultTimeZoneId`.

## States, steps, the contact key (#7588, DEC-323)

**Domain and application — built (layer 1/2); the page is layer 2/2.**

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
- **The e-mail and the name of a lead from the earlier form are anonymised with the contact** (owner 2026-10-26, #7588 3/3; DEC-323 item 3): closing the lead clears `Email` and — for a lead with no `Role`, where `SpaceName` holds a person's own name — blanks `SpaceName` in the same change; the migrations `ConversionLeadEmailAnonymised` and `ConversionLeadNameAnonymised` do the same for leads closed before. A lead from the board's form keeps its `SpaceName` (a space's name). An open lead keeps both, and its row shows them as before; a closed one shows an empty name — nothing is drawn for it on the board.
- **The limit of that anonymising, stated (owner 2026-10-26):** the address of a lead from the earlier form is also in the outbox payload of `ConversionLeadCaptured` and in the parameters of the administrators' notification row, and closing the lead does not erase either. The outbox is not rewritten (an immutable log). The earlier form is removed with the release flag `Release.Conversion.OwnerRequest` (`docs/process/feature-flags.md`), after which no new copy appears.
- **Dedupe after closing:** a closed lead no longer holds an address or a contact, so the `(email, city)` and `(contact, city)` lookups do not see it; a repeated application becomes a new lead. That is intended: a closed lead is closed.

## Discrepancies / backlog

- **No re-alert sweep** (see *Purpose*) — the DoD-required ruling, not a gap awaiting a fix.
- **No note on dismiss.** If a future need arises to record *why* a lead was skipped, that is a new
  decision, not an oversight here — see the row-action reasoning above.
- ~~`ResolvedBy` is still the operator's identity name, not a `PlatformActorId`~~ — **fixed by #6022**,
  in scope, alongside the same defect on the feedback queue. `ConversionLead.ResolvedBy` is now
  `PlatformActorId?`; `ConversionLeadAdminClient` resolves it to an email or masked phone via
  `IPersonAccountReader` for this page's resolution line (falling back to a short id when the account
  cannot be resolved), the same pattern `OperatorAuditAdminClient` already uses for the audit log.
