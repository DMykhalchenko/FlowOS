# Studios — directory and studio detail (`/platform/studios`) — page spec

> **D34 (DEC-302, owner 2026-10-13):** the list by state with chips; the card with the reason and «Відновити», «+7 днів», «Написати власнику».

| field | value |
|---|---|
| **Route** | `/platform/studios` (optional `?q=` — the search term, so a result can be linked to and reloaded) · `/platform/studios/{StudioId:guid}` — one studio |
| **Page files** | `src/Web/FlowOS.Web/Components/Pages/Platform/Studios/StudiosPage.razor` · `StudioDetailPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — never `Host`. Not a route attribute; same mechanism as [`../users/spec.md`](../users/spec.md) → *Required states*. DEC-138 lowers the floor for **reading** studios to Support; that role is granted to no one until #5971 is live and the level policies are wired (#5977), so this page ships on `platform.admin` and moves with the policy, not with a rewrite |
| **Archetype** | Tenant-Desktop — a directory and a record, flat divided rows. **Not a feed.** See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformSpaces.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; siblings: [`../users/spec.md`](../users/spec.md), [`../privacy-requests/spec.md`](../privacy-requests/spec.md)) |
| **Status** | spec-done — read-only slice (#5978, parent #5965) **plus status actions** (#5979): suspend / reactivate / deactivate on the detail, see *Status actions*. **Shipped in #5978: directory, and the detail's Статус, Власники and Підписка sections. Shipped in #6026: «Оплата клієнтів». Shipped in #6027: «Інтеграції». Shipped in #6029: «Telegram-бот».** Every section of the detail is now built; the page does not render a placeholder for them |

## Purpose

An operator has no way to answer «що з цією студією?» without SQL: `ITenantRepository` has no list-all query,
and the only per-studio facts anywhere are on the studio's own settings page, which a platform actor cannot
open. Three questions:

1. **Which studios exist, and in what state?** — the directory, all statuses.
2. **Which studio is this?** — search by name, slug or **owner**.
3. **What is going on with this one?** — status and how it got there, who owns it, whether it pays, whether
   its payment connection, integrations and Telegram bot work. One page, so support does not open five.

## Why this is not a feed cell

The same reason as [`/platform/users`](../users/spec.md): the ring is built from facets and `PlatformAdmin`
is authorization, not a facet (DEC-075). This page is *specifically* about studios the operator does not
belong to. A Host must never see it, and a platform admin must never see other studios' rows in their own
Host ring.

## What is NOT here — and why it is a decision, not an omission

- **No action beyond the three status changes.** No edit of name, slug or settings, no "open as the
  studio", no owner change, no delete. The only writes are suspend, reactivate and deactivate (*Status
  actions*, #5979); nothing else is planned. They are inline keys in the **Статус** section that open one
  confirmation sheet — the detail still has **no action dock** (a dock is a form's, and nothing here is
  submitted as a batch). The **directory has no action at all**: a status change is made from one studio's
  own page, where its name, owners and history are in front of the operator, never from a list row.
- **No studio-private data.** No client list, no bookings, no prices, no revenue, no messages, no schedule.
  An operator who needs those is asking a different question with a different audit (a tenant support
  session), which does not exist.
- **No credentials.** The payment connection and the Telegram bot are shown as *state*, never as a key,
  token or secret.

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · one
**line-field** (§4a) · flat divided rows · status **pill** (dot + text). No **Plate**, no card-fills, no
Inspector. The directory has the three chips of the board `PlatformSpaces` over a flat list (below).

### Directory (`/platform/studios`)

- **Header** — «Студії» + a muted line that states the state first («2 призупинені · 41 активна · 3
  деактивовані» / «студій немає»). Back link to `/platform` (`PlatformBackLink`, defined in
  [`../home/spec.md`](../home/spec.md) → *Navigation*).
- **Search line-field** — «Назва, адреса студії або власник». Submitted with Enter or the trailing key,
  **never per keystroke** (every search is audited; a row per keystroke would bury the real ones).
- **Chips** (board `PlatformSpaces`, D34-S1, #7555 layer 2) — «Усі N», «Призупинені N», «Pro N» above the list; one is
  pressed (`aria-pressed`), the default is «Усі». The counts are of the whole set, not of the search. A chip reads the list
  again with its filter and keeps the term last searched; `?f=suspended|pro` opens the page on one. «Налаштування N» (the
  setup-incomplete spaces) is on the board and is **not built yet**: the check behind
  `/account/tenant-unavailable?state=setup-incomplete` is not a reusable read on `main`.
- **List** — one flat list in the server's order, no status groups (a suspended space is one tap away on its chip). From
  768 px a header row «Простір · Тариф · Стан»; on a phone the name takes the first line, tariff and state share the second.
  **Активність** (#7555 layer 4) is the later of the last booking requested (Booking) and the last class held and closed (Attendance) — a moment, never a
  person — read for the rows drawn (a page at a time, «Показати ще» asks only for the new rows) and shown as «сьогодні», «вчора», «N дн. тому» within a week, then
  the date, in the studio's own days; a space with neither shows a dash. A failed read draws no value and says «Активність не вдалося отримати», never a dash
  that would read as «no activity».
- **Studio row** — the whole row is one link to the detail:

```
[ Студія «Дзеркало»        Pro        ● призупинено ]
[ Львів                                              ]
```

  Name; the city of the space's address (a dash when it has none); the tariff granted **now** — «Pro» (Trialing / Active /
  PastDue) or «без Pro»; the state in words — «активний», «призупинено», «закрито власником» (Deactivated). A row never shows
  an owner's name, a raw GUID, an email or a phone: a row is a list of studios, and the personal data of an owner stays
  behind the detail (which is audited). The public address and the owner count left the row with the board; the «since when»
  of a status stays on the detail.
- **Bounded** — a page of at most 50 rows, then «Показати ще». Says «показано N з M» whenever it is not
  the whole set; a capped list that reads as complete is the defect named in AGENTS.md → *Evidence*.

### Detail (`/platform/studios/{StudioId}`)

**The card** (board `PlatformSpaces`, D34-S2, #7555 layer 3) opens the detail: five rows above the sections —
**Стан** («Призупинено з 10 жовтня», the date of the newest recorded change, none when the trail has none; under it the
closed display reason of #7540, «оплата тарифу не пройшла», never the operator's text — that stays in the history),
**Власник** (the first owner by NAME — #7555 layer 6: the student profile's, the practitioner profile's as the fallback, the one name every place shows — over the masked phone,
«і ще N» for more; an owner with no profile, or a name that could not be read, stays by the masked e-mail `n•••@gmail.com` — masked in the read, DEC-315), **Тариф** (the plan, its state and since when, «без Pro» with none), **Учні** and **Цього тижня**
(two numbers, never a person; a failed read says «Не вдалося отримати» with a retry, never a zero), and the line that the
operator does not open a space's schedule, students or payments. **Not built yet:** the owner's name (no module the
Platform query may read holds it), **Ліміти** (#7555 layer 5, owner answer 2026-11-26): the plan's limit and the space's use in ONE row. Without Pro «зали в оренду 2 з 3 · онлайн 4 з 5 на тиждень»
(the limit from `IPlanQuotaQuery`, the halls counted by the very arithmetic the guard on the rental terms uses, the online classes of the studio's current Monday-to-Monday week counted
as the weekly quota counts them; «· понад ліміт» when a number is over); with Pro «без ліміту» and, under it, the use «зали в оренду 2 · онлайн 4 на тиждень». Numbers only; a failed
read says «Не вдалося отримати» with a retry, never «без ліміту». **«+7 днів»** (#7555 layer 7, DEC-320) sits in the action row beside «Відновити»: the ONE grace of a case of non-payment, 1–7 days, a reason, an audit entry — the very command of the subscription's page (`GrantGraceAsync`, Operator+), through the same confirmation sheet. It is drawn only where the aggregate would accept it (the subscription is PastDue or lapsed by dunning, not the operator's own suspension, no grace given in this case — `StudioSubscriptionSummary.GraceOffered`), and after it the card says «Відстрочку надано» without re-reading the studio (opening a studio is itself audited). The name comes through the narrow contract `IStudioOwnerNameReader` (Platform asks, the composition root fills it from the two profiles), for the studio's own owners only and after the opening was audited. **Not built yet:** the action
«Написати власнику» (a later layer, after D52-X28).

Header: back link to the directory, the studio's name, the status pill. Then sections, each a heading over
plain rows, each **fetched from its own module** (below) so one failing does not blank the page:

| Section | Facts, in words | Comes from |
|---|---|---|
| **Статус** | current status; **history** — every change with when, who (operator's display name) and the reason | Platform — the operator audit trail, filtered to this studio |
| **Власники** | email, masked phone, account key shape; whether the account is locked once #5976 exists | Platform — identity |
| **Підписка** | plan, state (active / trial / past due / cancelled), since when; a link «Деталі підписки» → `/platform/subscriptions` (the invoice detail is #5983, not here) | Platform — subscriptions |
| **Оплата клієнтів** | is a payment-provider connection present; which provider; **connected / disconnected / failing** and the last failure's date | Payments |
| **Інтеграції** | per integration: name, connected or not, last failure's date | Integrations |
| **Telegram-бот** | is a bot configured for this studio; alive / not | Integrations (Telegram) |

- **Status history is the operator audit trail, not a new store.** `Tenant` keeps only its *current*
  `Status`; the reason and actor of a change live only in the domain events and in `admin_audit_logs`, which
  #5971 migrates into the central trail (ADR-0022 §4). The history section reads that trail. Until that
  migration has run there may be no entry for a studio that changed status long ago — the section says
  «Змін статусу не записано» and **never** «змін не було»: an absence of a record is not a record of absence.
- **Owners are people, not a column.** `Tenant` has no owner field; a studio's owners are the accounts with
  the Host role on that tenant. The list is **capped** and says «показано N з M».
- **Unknown is not a claim, per section.** A section whose query failed says «Не вдалося отримати» with a
  retry. It never renders as an empty or healthy state — the same rule as the users page's emptiness
  indicator, and for the same reason: a failed check is not a clean result. A missing *connection* is a fact
  («Підключення немає»); a failed *lookup of* the connection is not.
- **«Оплата клієнтів» as built (#6026):** one row per provider the studio has connected — provider, **Підключено**
  (with «перевірено d MMM» once the provider has accepted the credential) or **Відключено з d MMM**, then
  «збоїв не записано». The Payments module records **no connection failure** today (`PaymentProviderConnection`
  has a status and `LastVerifiedAt`, nothing else; a declined card is a customer's payment failing, not the
  connection failing), so the «failing» state and a failure date are **unreachable and not built** — adding them
  starts with Payments recording a failure, not with this page. The section is read only after the studio's
  opening was audited, and returns state only: no credential, key or payout destination.
- **«Інтеграції» as built (#6027):** one row per (provider, capability) the studio has ever set up — «Google · Синхронізація
  календаря» — with **Підключено** / **Не підключено** and «останній збій d MMM» or «збоїв не записано». Connected means
  a credential is held and not revoked. A failure is only what Integrations **recorded**, from three places, each dated:
  a failed connect or token refresh in the integration event log; the integration itself while it sits in Error or
  Degraded; a calendar-sync record that failed or was abandoned. The latest of them is shown; none means «збоїв не
  записано», never «працює» — nothing here probes Google or Meta. The query returns state only: no token or account
  reference and no error text, so nothing can be leaked from it.
- **«Telegram-бот» as built (#6029):** «Бота не налаштовано.» when the studio never connected one, otherwise one row —
  **Увімкнено** or **Вимкнено з d MMM** — then «збоїв не записано». The Telegram module records **no bot failure**
  per studio (the webhook health check probes Telegram live and process-wide and stores nothing), so «alive / not»
  and a failure date are **unreachable and not built**; adding them starts with Telegram recording a failure, not
  with this page. State only: no bot token, webhook token or secret.
- **Payment and bot health are only what those modules already know.** «Не працює» requires a recorded
  failure with a date. With none recorded the row says «Збоїв не записано», not «працює» — this page does
  not probe a provider or a bot; it reports what was recorded.

## Status actions (#5979)

The three lifecycle commands that already exist on `Tenant` — `SuspendTenantCommand`, `ActivateTenantCommand`,
`DeactivateTenantCommand` — each carry the operator's `PlatformActorId` (`OperatorContext`) and stage one
operator audit entry **in the same transaction as the status change**, so an unaudited change does not
happen (ADR-0022; the reason the read side already fails closed). This slice gives them a surface; it adds no
new state and no new command.

### Which keys, in which state

The keys sit in the **Статус** section, under the current-status row and above the history — beside the fact
they change. They are plain text keys (§3: take-coloured for the constructive one, `--ouchre-ink` for the
destructive ones; no fill, no full-width bar, no dock — a lone key here is not a form's submit).

| Studio is | Keys offered | Why |
|---|---|---|
| **Активна** | «Призупинити» · «Деактивувати» | both are reachable from active |
| **Призупинена** | «Відновити» · «Деактивувати» | reactivation is the constructive move and comes first |
| **Деактивована** | none — the row says «Деактивація остаточна: студію не можна ні відновити, ні призупинити» | `Tenant.Activate` and `Tenant.Suspend` both refuse a deactivated studio (`tenant.already_deactivated`); offering a key the domain will refuse would be a lie. Not hidden silently either: the reason is stated |

A key is never shown disabled-with-no-reason. If the operator's role does not allow it (below) the keys are
**absent**, and the page says nothing about them — a permission the operator does not hold is not a state of
the studio.

### One confirmation surface, three actions

A phone opens a **bottom sheet**; ≥ tablet a **centred dialog ≤ 640px** (§4: a dialog is allowed here
because the action is destructive; the sheet is the phone form of the same surface — the pattern
[`../users/spec.md`](../users/spec.md) → *Confirmation* set for #5975, reused rather than re-invented). It
does **not** open from inside another sheet (page-canon §6a #2494) — the detail is a route, not a pane.

Contents, in order:

1. **The action's name and the studio's** — «Призупинити студію «Дзеркало»». Confirmation copy names the
   resource and the consequence (§4).
2. **What changes, in words, and what does not.**
   - *Призупинити* — «Публічна сторінка студії стане недоступною, її користувачі не зможуть працювати в ній,
     а клієнти — записатися, доки студію не відновлять. Дані студії, підписка та платіжне підключення не
     змінюються.»
   - *Відновити* — «Публічна сторінка, робота студії та запис знову доступні.»
   - *Деактивувати* — «Студію буде вимкнено **назавжди**: її не можна ні відновити, ні призупинити. Дані не
     видаляються.» This is the one irreversible action, which is why it is the one that asks for more than a reason.

   The sentences state only what was **measured** (below, *Verified*); a consequence
   the code does not produce is not written down because it sounds proportionate.
3. **Reason** — a §4a line-field, **required, ≥ 10 characters after trimming**, for *Призупинити* and
   *Деактивувати*; **absent for *Відновити*** (`ActivateTenantCommand` carries no reason, and inventing a
   field the command cannot store would be a control that does nothing). The reason is stored in the audit
   entry and shown on this page's history, so the hint says so: «Запишеться в журнал і буде видна в історії
   студії.»
4. **Typed confirmation — *Деактивувати* only**: «Щоб підтвердити, введіть назву студії: «Дзеркало»», a
   second line-field. The primary stays disabled until the trimmed text equals the studio's name
   (case-insensitive, ordinal). Suspend is reversible and does not ask for this; making it ask would teach
   the operator that the typing is a formality, which is what weakens it for the one action where it matters.
5. **One primary key** — «Призупинити» / «Відновити» / «Деактивувати» — and «Скасувати». The primary for the
   two destructive actions is `--ouchre-ink`, **never pre-focused and never the Enter default** of the reason
   field; «Відновити» is take-coloured. Enter in a field never submits.

The primary is **disabled until every requirement above is met**, and the disabled key does not explain
itself — the unmet field does, inline under its own line (§4a *Validation*: per-field, never toast-only).

### After the action

The sheet closes onto the page with a one-line result — «Студію призупинено.» / «Студію відновлено.» /
«Студію деактивовано.» — the status pill and the key set update, and the history gains the new entry. The
result states **what the studio's status is now**, read back, not what the click intended:

- if a **second operator changed it first**, the aggregate treats the repeat as a no-op (no event, hence no
  audit entry) and the page says «Студія вже була призупинена — змін немає» with the actual status, not
  «призупинено»; success is claimed only for a change that was made;
- if the change is refused as **deactivated**, the page re-reads and shows the terminal state (above).

### Refusals — typed, each has a test

| Key | Meaning | Shown as |
|---|---|---|
| `tenant.reason_required` | empty or shorter-than-minimum reason on suspend / deactivate — **new domain invariant**: today `Tenant.Suspend/Deactivate` accept any string, including an empty one | inline under the reason field |
| `tenant.already_deactivated` | suspend / reactivate on a deactivated studio (exists) | the terminal-state row; page re-reads |
| `tenant.not_found` | the id resolves to nothing (exists) | «Студію не знайдено» |
| `platform.not_platform_admin` | the caller is not a platform actor — evaluated **on every call**, not once at render | permission-denied state; nothing written |
| `platform.operator_identity_missing` | no resolvable operator id on the request (exists on the legacy endpoint) | the generic failure line; nothing written |

A refusal writes **no audit entry** (nothing changed) and **no partial state**: the status change and its audit
entry are one `SaveChanges`.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8 — and, specific to this page:

- **action: submitting** — the sheet's primary shows a loading state and every field and key in it is
  disabled; **the sheet cannot be dismissed mid-write** (a dismissed sheet over an in-flight change reads as
  "cancelled" while the change lands anyway).
- **action: failed** — the sheet **stays open** with the reason and typed name intact and says «Не вдалося
  змінити статус. Нічого не змінено.» **only when that is known**: after an unexpected failure the page
  re-reads the status before the sentence is chosen, and if the change did land it says so instead. Unknown is
  not a claim (AGENTS.md → *Evidence*).
- **action: done / no change** — the two result lines under *After the action*.

- **directory: no studios** — «Студій ще немає». A fresh installation; not an error.
- **no match** — «Студій за цим запитом не знайдено», and it says what was searched («назва або адреса» /
  «власник»), so a mistyped owner does not read as "no such studio".
- **detail: unknown studio** — a GUID that resolves to nothing: «Студію не знайдено», a link to the
  directory. **It writes no "open" audit entry** — nothing was opened.
- **detail: section failed** — per section, as above. The page renders with the sections that answered.
- **permission-denied** — a signed-in Host reaching either route: says the platform, not the studio, owns
  this surface; links back to `/me/feed`. Evaluated in-page through `IPlatformAdminGate` →
  `IClientPermissionCheck`, and it gates **every data call**, not only the render.
- **audit failed** — the audit write for a search or an opening failed: **no data is shown**, the page says
  «Не вдалося записати в журнал — дані не показано» with a retry. This is the ADR-0022 fail-closed rule made
  visible; it must not degrade to showing the data "just this once".

## Behaviour

- **Data** — queries only: `ListStudiosForOperatorQuery(term, cursor)` and `GetStudioForOperatorQuery(id)`.
  Each composed fact is its **own module's** platform-admin query under that module's
  `Application/PlatformAdmin/` (ADR-0022 §3 — the only code allowed to span tenants), each taking a
  mandatory `OperatorContext`. The Web layer composes; no module reads another's schema.
- **Client** — `IStudiosAdminClient`, a Web-layer client resolving its handlers **per call** from a fresh
  `IServiceScopeFactory` child scope (ADR-0014, `WebClientScopeIsolationGuardTests`) — the section queries
  run concurrently, which is exactly the circuit-scoped `DbContext` race that rule exists for. Separate from
  any studio-facing client.
- **Term** — matched as studio name or slug; a term that looks like a phone or an email is matched against
  owners. Ambiguous input is tried as each in turn, not guessed; the no-match state says which were tried.
- **Responsive** — one column at every width. Under 640px a row's second line wraps rather than truncating.
  Every control ≥44px hit area, 16px body text.
- **Writes** (#5979) — `SuspendTenantHandler` / `ActivateTenantHandler` / `DeactivateTenantHandler`, reached
  through `IStudiosAdminClient.ChangeStatusAsync(studioId, action, reason, …)` (same per-call
  `IServiceScopeFactory` child scope; the `OperatorContext` is built from the signed-in operator's id). The
  handlers return `TenantStatusChangeResult(Status, Changed)` so the page can say «no change» for a repeat.
  The **page re-asks `IPlatformAdminGate` immediately before every write**, exactly as it gates the reads (the
  gate covers every data call, not the render): a session that lost the role between render and click writes
  nothing. `IStudiosAdminClient.GetStatusAsync` reads the studio's status alone, un-audited (it discloses no
  personal data) — it is how the page learns what became of a write whose outcome it could not read. The legacy `/admin/tenants/{id}/*` endpoints (#5960) stay as they are — same handlers, same
  audit; this page is a second caller, not a fork.
- **Opening a studio does not touch its `Tenant`**; only the three actions do, and each only when the status
  actually changes.
- **Verified — what the *what changes* sentences rest on.** (a) **Measured live** (#5979, local dev database,
  a real click on «Призупинити» then «Відновити», `demo-s7`): an anonymous `GET /s/{slug}` returned **404
  while the studio was suspended and 200 after reactivation** — the public page IS blocked, which reading
  `TenantSuspensionMiddleware` alone had not established (it acts on *authenticated* tenant users; a public
  page is anonymous). (b) A suspended studio's signed-in users are redirected to `/account/tenant-unavailable`
  by that middleware — so the copy says they «cannot work in it», not «cannot sign in»: they can still sign
  in, and are turned away on the next request. (c) `Booking` refuses with `tenant.suspended` — **read in
  code and covered by the existing booking tests, not driven through a live booking in this slice**.

## Audit — what is recorded (ADR-0022 §2)

- **A search** with a term → one entry, `platform.studios.search`, the term **stored masked** (an owner's
  phone typed here is personal data). A search with **no term** (opening or paging the directory) is a
  queue list carrying no personal data and is **not** audited (§2, last bullet).
- **Opening a detail** → one entry, `platform.studios.open`, `SubjectKind = Studio`, `SubjectId` and
  `SubjectStudioId` both the studio's id. The detail shows owners' contact data, so it is a detail view that
  shows personal data: audited **once per opening**, not once per section.
- **Both are written by the read, before the data is returned**, from the query's own scope, and a failed
  write returns no data (*audit failed*, above).
- **A status change** (#5979) → one entry, `platform.tenants.suspend` / `.activate` / `.deactivate`
  (`OperatorAuditActions.Tenants*`), `SubjectKind = Studio`, `SubjectId` and `SubjectStudioId` both the
  studio's id, the **reason** for suspend and deactivate (none for activate), staged in the same
  `SaveChanges` as the status. **A repeat is not recorded** — the aggregate raises no event, so the trail
  holds what *changed* (existing handler behaviour, kept). A refusal writes nothing. The reason is
  operator-typed free text and is stored as typed; the sheet says so («Запишеться в журнал…»), and nothing
  else typed into the sheet — the confirmation name — is stored.

## Decisions and open items

**Decided elsewhere and applied here:** the read-audit rule and its granularity (ADR-0022, DEC-135); the
operator's role floor for reading studios (DEC-138); one central trail rather than a tenant-keyed one.

**Assumptions this spec makes and asks to have confirmed** (each changes the page, none changes the
architecture):

1. **The directory list is not audited when there is no search term** — it shows studio name, address, the
   number of owners and status only, none of which is personal data.
2. **Owners appear on the detail with full email and masked phone** — the same floor as
   [`/platform/users`](../users/spec.md) (last four digits) and the same email visibility as
   [`/platform/privacy-requests`](../privacy-requests/spec.md).
3. **Detail as its own route**, not an in-page Inspector, so an opening is one navigation and one audit entry
   and a studio can be linked to from the audit log page (#5973).

**Assumptions #5979 makes and asks to have confirmed** (each changes the page, none changes the architecture):

4. **Minimum reason length is 10 characters** — the same floor #5975 set for repair actions, so the operator
   surface has one number, not one per page. It is a domain invariant (`tenant.reason_required`), not a
   client check, so the legacy `/admin/tenants/*` endpoints inherit it: an empty reason there is refused too.
   Existing callers that pass a shorter reason will now be refused; **which callers and tests do so is not yet
   measured** — it is a grep of `Suspend(` / `Deactivate(` to run before the invariant lands, not a claim here.
5. **Reactivation asks for no reason.** `ActivateTenantCommand` has none, and the issue's DoD requires one for
   suspend and deactivate only. Recording *why* a studio was restored is arguably as useful as why it was
   suspended; that would be a command change, so it is raised here rather than added quietly.
6. **After an action the page does not re-read the studio, so no second `platform.studios.open` entry is
   written.** The pill, the key set and the history line come from the write's own result and are applied
   locally; the next real navigation reads the trail as usual. **Decided against a "reload" flag on
   `GetStudioForOperatorQuery`:** a flag that skips the open-audit would be a bypass of the fail-closed read
   audit (ADR-0022) for any caller that sets it. The local history line uses the operator, action, reason
   and time the write just recorded; it is not shown for a write whose outcome had to be read back (the next
   opening shows the real entry).
7. **Typed-name confirmation is case-insensitive and trimmed.** Its job is to prove the operator read which
   studio this is, not to be a typing test; an exact-case rule would fail on a studio named «yoga Room»
   without protecting anything.

## Discrepancies / backlog

- **`data-access.md` promises tenant-aware query filtering by default; none exists** (measured in ADR-0022).
  The directory query therefore *is* a query without a `TenantId` predicate, and it lives in
  `Application/PlatformAdmin/` for that reason and no other.
- **No status timestamp on `Tenant`.** «З 3 верес.» is derived from the trail; a studio whose change predates
  the trail's migration shows no date. A column with an invented backfill would be worse (the same call the
  users page made about account creation dates, #5879).
- **The subscription and payment sections link onward but do not duplicate** #5983's invoice detail.
- **`PlatformBackLink` and the home «Розділи» row** — «Студії» → `/platform/studios` joins the home
  ([`../home/spec.md`](../home/spec.md) → *Navigation*) with the implementation, not before; an entry to a
  route that does not exist is a dead link. It gets no account-menu entry of its own (#5972).
