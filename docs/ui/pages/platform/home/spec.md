# Platform home — work queues and navigation (`/platform`) — page spec

> **D34 (DEC-301, owner 2026-10-13):** the operator frame — a rail, the tree of 6 groups, a list and a panel; «Потребує уваги» and «Тиждень у числах».

| field | value |
|---|---|
| **Route** | `/platform` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Home/PlatformHomePage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see *Required states* |
| **Archetype** | Tenant-Desktop — an overview of work queues, flat divided rows. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformOverview.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; siblings: [`../privacy-requests/spec.md`](../privacy-requests/spec.md), [`../users/spec.md`](../users/spec.md)) |
| **Status** | spec-done — first slice of the backoffice foundation (#5972, feature #5961, epic #5878) |

## Purpose

The platform-operator pages exist but nothing connects them: `/platform/legal`, `/platform/privacy-requests`,
`/platform/subscriptions` and `/platform/conversion-leads` are reachable only from the account menu, and
none of them says what is waiting elsewhere. An operator has to open each one to learn that a privacy
request is close to its deadline. This page answers one question on one screen: **what is waiting for me,
and where do I go to do it.**

It is an overview, not a workspace. Every row is a queue with a count and a link to the page that works it;
nothing is done here.

## Why this is not a feed cell

Same reason as [`/platform/privacy-requests`](../privacy-requests/spec.md) and
[`/platform/users`](../users/spec.md): a feed cell is a role-scoped cell in the Стрічка ring, the ring is
built from **facets**, and `PlatformAdmin` is authorization, not a facet (#2583, DEC-075). There is no ring
to project a cell into, which is the case page-canon §6 reserves for stating a reason.

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · flat divided
rows · status **dot + text**. No **Plate**, no card-fills, no tiles-with-big-numbers, no filter pills, no
table, no action dock — there is no action on this page.

- **Header** — «Платформа» and a muted line that states the state first («черг, що потребують уваги: 2» /
  «нічого не чекає»). The line counts only queues whose count is known; see *Unknown is not zero*.
- **«Черги»** — one row per work queue that **exists in the product today**. Each row: queue name, the count
  in words, an optional second fact, and the whole row is one link to the queue's page.
- **«Розділи»** — plain navigation rows to platform pages that are not queues (users, legal documents,
  subscriptions, audit log). Same row shape, no count.

### Queue row anatomy

```
[ Запити на приватність                                       ]
[ відкритих: 3 · прострочених: 1                                 ]
[ ● Потребує уваги                                            ]

[ Ліди                                                        ]
[ неопрацьованих: 2                                            ]
[ ● Є що робити                                               ]

[ Запити на приватність                                       ]
[ Не вдалося порахувати                                       ]
[ ○ Невідомо                                                  ]
```

- **Count in words**, never a bare number in a badge: «відкритих: 3», not «3». The row is a sentence about
  what waits. The label-then-number form is deliberate: Ukrainian needs three plural forms, and a wrong
  plural on an operator screen reads as a defect in the record (the privacy queue makes the same choice).
- **A capped read prints a lower bound.** The two queue queries return at most 200 rows; a count that hit
  that cap prints «200+», never «200» — a capped list that reads as complete is a false completeness.
- **Status is dot + text**, the text always `--sumi-2` (the AA rule from [`../legal/spec.md`](../legal/spec.md)),
  the dot carrying the colour. Three values: **«Потребує уваги»** (something is past its deadline),
  **«Є що робити»** (open, nothing overdue), **«Порожньо»** (a known zero — the good state), and a fourth,
  **«Невідомо»**, with its own hollow dot (`--sumi-4`) so it never reads as any of the others.
- **Order**: queues that need attention first, then ones with work, then empty, then unknown. Within a
  group, the order is fixed (privacy, leads), not by count, so a row does not jump between loads.

## Unknown is not zero

A count that could not be computed renders as **«Невідомо»**, never «0» and never «Порожньо» (AGENTS.md →
*Evidence*). Each queue is counted by its own query, resolved from its own fresh `IServiceScopeFactory`
child scope (ADR-0014), and a failure of one **degrades only its row** — the page does not fail as a whole
because one module did not answer. The header line counts known queues only and says so when any row is
unknown («… · не пораховано черг: 1»).

A queue that **does not exist yet is absent, not zero**. This page shows no row for duplicate
identities until the feature that owns it is built (#5879): a «0» there would assert that the operator
has looked and found nothing, when nobody has looked. That feature adds its own row in its own PR, with
its own count query — this spec fixes the row shape, not the queue list.

## Queues in this slice

| Queue | Route | Count | Second fact | Needs attention when |
|---|---|---|---|---|
| Запити на приватність | `/platform/privacy-requests` | open requests | how many are overdue | ≥1 overdue |
| Ліди | `/platform/conversion-leads` | unanswered leads | — | never (no deadline) |
| Відгуки | `/platform/feedback` | open messages (New + In progress) | — | never (no deadline) — [`../feedback/spec.md`](../feedback/spec.md) |
| Застряглі події | `/platform/outbox` | stuck messages (`Attempts >= MaxAttempts`, unhandled) | — | never (no deadline; a live queue, not a window) — [`../outbox/spec.md`](../outbox/spec.md) |

«Overdue» is **not redefined here**: it reads `PrivacyResponseDeadlines.FulfilmentPromise`, the same
constant the privacy queue page and the sweep that escalates before the deadline read (#4621), so the home
and the queue cannot mean different things by «прострочений».

## Navigation

- **«Розділи»**: «Користувачі» → `/platform/users`, «Студії» → `/platform/studios` (#5978), «Практики» → `/platform/practitioners` (#5980), «Юридичні документи» → `/platform/legal`, «Підписки» →
  `/platform/subscriptions`, «Журнал аудиту» → `/platform/audit` (#5973), «Ролі» → `/platform/roles` (#5977), «Метрики» → `/platform/metrics` (#5990), «Сповіщення та SMS» → `/platform/notifications` and «Інтеграції та воркери» → `/platform/integrations` (#6930 — both existed with no door; they are operability pages of the same kind as «Метрики», each gated at `PlatformSupport` (DEC-138), the level «Метрики» already uses, so a row is never shown to someone its page would refuse). They have no count, and a count that is not a queue would only be decoration — a metric is a fact about the past window, not work owed, so it belongs here and not under «Черги» even though it has numbers on it.
  «Користувачі» is a section, not a queue, until #5879's duplicate-identity report is given a count query —
  that is when it becomes a row under «Черги».
- **Every platform page links back** to `/platform`: a back link in the header of `legal`, `privacy-requests`,
  `subscriptions`, `conversion-leads`, `feedback` and `users`, top-left ghost per the back-nav
  convention. It is defined once, here, and rendered by one shared component (`PlatformBackLink`); the
  pages' own specs do not repeat it.
- **`FlowAccountMenu`** — the platform group is reduced to **one** entry, «Платформа» → `/platform`; the four
  per-page entries move to this page's rows. One entry keeps the menu short as the backoffice grows (the
  epic adds a dozen pages), and it makes the home the only door, which is what makes the queue counts
  visible to everyone who enters. The entry is still empty for anyone who is not a platform admin, resolved
  by `MainLayout` (`components/FlowAccountMenu/spec.md` → #5612).

## Required states

`loading` · `empty` · `ready` · `permission-denied` — page-canon §8 (`error` is per row, below) — and, specific to this page:

- **loading** — skeleton rows matching the final row height (zero layout shift); each row settles on its
  own as its count returns, so a slow queue does not hold the others back.
- **empty** — every known queue is a known zero: «Нічого не чекає». The good state, no call to action.
- **row unknown** — described above, per row, with a retry on the row («Спробувати ще раз»).
- **error** — there is **no whole-page error state**: no count throws (a failed one is «unknown» on its own
  row), and the permission check is the only other call. A page-level error would be a state nothing can
  reach.
- **permission-denied** — a signed-in Host reaching the route. Says the platform, not the studio, owns this
  surface; links back to `/me/feed`. Evaluated in-page through `IPlatformAdminGate`, for the reasons and
  with the mechanism of [`../privacy-requests/spec.md`](../privacy-requests/spec.md) → *Required states*, and
  it gates **every data call**, not merely the render — no count is fetched for a caller who is refused.

## Behaviour

- **Data** — one query, no commands: `GetPlatformWorkQueueCounts`, composed in the Web layer from each
  module's own count query. It writes nothing and reads no personal data (counts and ages only), so it is
  **not** an audited read; the audited cross-tenant read path (#5963) applies to the queues' own pages, not
  to a count.
- **Client** — `IPlatformWorkQueueClient`, a Web-layer client resolving its handlers per call from a fresh
  `IServiceScopeFactory` child scope (ADR-0014, `WebClientScopeIsolationGuardTests`).
- **Responsive** — one column at every width. Designed at 390px first; the whole row is the hit area
  (≥44px tall), 16px body text, no hover-only affordance. From tablet width the row keeps its shape and
  the column stays ≤ 640px rather than stretching.

## What is NOT here

- No action of any kind: nothing is resolved, answered, suspended or repaired from this page.
- No chart, no trend, no metrics: that is `/platform/metrics` (#5990), a different question.
- No per-row preview of the queue's items — the queue page is one tap away and owns that.
- No zero for a queue that does not exist yet (above).

## Discrepancies / backlog

- **Rows for duplicate identities** arrive with #5879. The feedback row (#5981) and the stuck-outbox-
  events row (#5987) have already shipped, each updating the table above; none of these is a reason to
  widen this page.
- The **audit log** entry (`/platform/audit`, #5973) is a «Розділи» row — landed with that page
  (`pages/platform/audit/spec.md`).

## «Потребує уваги» — the list of the 1440 frame (#7553, layer 3 of 3)

From 1200 px the board `PlatformOverview` draws, in place of the phone's header, queues and sections, a list titled «Потребує уваги · N»: one row per thing that waits for the operator, each with a dot, a name, one line of counts and **one** button into the page that works it. The tree beside the page is the way to the sections. Below 1200 px the page is what it was.

**Order, by term and harm:** legal terms (privacy requests) → failures to reach a person (delivery failures of the last day, stuck outbox events) → the state of spaces (suspended) → feedback and leads. The board's «documents» row (a policy draft with no translation) has no read behind it yet and is **absent, not zero**.

| Row | Source | Dot | Button |
|---|---|---|---|
| Запити на приватність | `PrivacyRequests` queue count (open, overdue) | red when one is overdue, else amber | Відкрити |
| Збої доставки | notifications that failed with no retry coming, last 24 h (`GetNotificationDeliveryOutcomesForOperator`) | red | Переглянути |
| Застряглі події | stuck outbox count | amber | Переглянути |
| Призупинені простори | `GetStudioStatusCounts` (`Suspended`) | amber | Відкрити |
| Відгуки | feedback queue count | green | Читати |
| Ліди | conversion-leads queue count | green | Відкрити |

**No row names a person.** The board's example row names one («Запит на видалення даних · Ірина М.»); the product does not: a row is a queue with a count, and a person's data opens only through the privacy request itself. Neither a phone, a mail address nor a studio name is on a row.

**Unknown is not zero.** A queue known to be empty is not a row; one that could not be counted **is** a row with a hollow dot, «Не вдалося порахувати» and a retry button, and the title says how many could not be counted. A capped count prints «200+». Nothing waiting says «Нічого не чекає».

## «Тиждень у числах» — the weekly card (#7553, layer 2 of 3)

Board `PlatformOverview` draws, right of the list at 1440 px, a card of six sums over the last seven days (D34-O2). It is **sums only**: no row of it names a person or a phone, and opening one person's data goes only through a privacy request.

| Figure | Source | Note |
|---|---|---|
| Активні простори | `GetStudioStatusCounts` (`TenantStatus.Active`) | no change figure: the platform keeps no history of how many were active a week ago |
| Записи на заняття | `CountPlatformBookings` over [now−7d, now) and the week before | every booking **requested** in the window, whatever became of it afterwards (a cancelled or declined one is counted): the read is by request time, not by status. «+N %» only when the previous week had some; a change from zero has no percentage; a drop carries no tone of its own (the board draws only a rise) |
| Нові облікові записи | `GetNewAccountCounts` over `AspNetUsers.created_at_utc` | «з них без телефону»; **«Невідомо» until the 7 days are covered** by stamped registrations (older accounts carry no time) |
| Коди входу · SMS | `GetSmsSpendForOperator` × `Platform:SmsPricing:PricePerCodeUah` (1,26 ₴) | the sum is an estimate: always «≈», rounded to a whole hryvnia; the count is an upper bound on the codes sent |
| Коди входу · Telegram | `CountTelegramSignInCodes` | «0 ₴» |
| Доставка повідомлень | `GetNotificationDeliveryOutcomesForOperator` | delivered over delivered plus **final** failures (a failure with a retry coming is not an outcome); no traffic is «Невідомо», never 100 % |

Every figure is read by its own query from a fresh `IServiceScopeFactory` child scope (`IPlatformWeekClient`, ADR-0014) and settles on its own; a failed read says «Невідомо» on that figure only.

The week's label names the seven days in the studio's zone (`StudioTime`), not UTC's.

**Where it is drawn.** From 1366 px (the scale's widest step, `BreakpointScaleCssGuardTests`), to the right of the list (`.ph-frame` grid). Below that width the card is **not rendered**: the boards draw it at 1440 only, and a phone drawing of it is a board to be made (`board-authoring.md`), not a layout to guess in code.

## The operator frame (#8400, layer 1 of 4)

Every `/platform/*` page sits in `PlatformLayout` (`Components/Pages/Platform/_Imports.razor`): from 768 px the tree `PlatformTree` — six groups, fifteen rows (D34-F2, board PlatformOverview) — stands beside the page in a 250 px column; below it nothing is drawn and the page is the phone screen it was, with its «← Платформа» link (hidden on wide, where the tree is the way back). A counter is drawn only where a count exists and is above zero (privacy requests, leads, feedback, stuck outbox; red for the legal row and delivery failures only); a row with no count source, a failed count and a zero draw none. The tree is drawn for an operator only. Layers 2–4: the selected-row card, contact masking, the routes wired to the card.
