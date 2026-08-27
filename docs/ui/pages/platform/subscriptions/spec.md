# Subscription ledger & comp (`/platform/subscriptions`) — page spec

| field | value |
|---|---|
| **Route** | `/platform/subscriptions` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Billing/SubscriptionsPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see *Required states* |
| **Archetype** | Tenant-Desktop — a ledger with one per-row action, flat divided rows. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) (page-canon §8a; siblings: [`../privacy-requests/spec.md`](../privacy-requests/spec.md), [`../conversion-leads/spec.md`](../conversion-leads/spec.md)) |
| **Status** | spec-done |

## Purpose

A `SubscriptionDiscount` is a percentage off a subject's **platform** subscription; 100% is a **comp** —
the subject keeps its Pro entitlement and the billing scheduler never contacts the acquirer for it
(`InitiateSubscriptionChargeHandler` short-circuits to `RecordCompedRenewal`). `GrantSubscriptionDiscount
Handler` (#4537) shipped tested and **callerless**: a comp could only be granted by a hand-written SQL
statement against the production database, which is the one thing [`AGENTS.md` → *Production*] forbids
outright. This page is that handler's caller.

It is deliberately a **ledger with an action**, not a form on its own: the question an operator actually
arrives with is «who is already comped, and on what grounds» — a form that only writes would let the same
partner be comped twice with two different reasons and show neither. The reason text is therefore shown on
the row, not stored and hidden, for the same purpose the privacy queue shows its resolution note: it is
what makes this an audit trail rather than a button.

## Why this is not a feed cell

Same reasoning as both siblings: `PlatformAdmin` is authorization, not a facet, so there is no shell in the
Стрічка ring to put this cell in (DEC-075).

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · flat divided
rows · one plain action key per row · an inline **Form** under the acting row (§4a fields + a three-key
dock), the privacy queue's shape. No **Plate**, no card-fills, no filter pills, no Inspector, no table.

- **Header** — «Підписки» + a muted count line: «N підписок · M зі знижкою».
- **Two sections.** «Зі знижкою» first, then «Решта» — an operator comes to this screen about the comped
  set far more often than about the paying one, and the comped set is the one that costs money silently.
- **Flat divided rows**, hairline `--line` divider, no card border, no `flow-panel`.

### Row anatomy

```
[ Сінтез                    ● Активна · до 12 вересня        100% · партнерська угода · безстроково   Знижка ]
[ oksana@example.com        ● Пробний · до 3 вересня                                                  Знижка ]
```

- **Subject label is load-bearing** — a studio renders its **name**, a practitioner their **email**. A
  subscription's subject is an opaque `(Kind, Guid)` by design (`SubscriptionSubject`), and a raw GUID on
  screen is both forbidden (page-canon §8) and useless: an operator cannot tell which studio they are
  comping from one. The label is resolved at the Web boundary — the tenant's name from the Platform
  module's own `ITenantRepository`, the practitioner's address from Identity, which only a Web class may
  read (#3142). A subject whose label cannot be resolved renders «(видалений суб'єкт)» in italic — the
  same italic-fallback treatment the privacy queue gives a deleted account — never the GUID.
- **Status is dot + text**, never colour alone: Пробний · Активна · Прострочена · Призупинена · Скасована.
- **Discount line** — «100% · <причина> · безстроково» or «… · ще N періодів». Absent, not empty, on a row
  without one.
- **One row action, «Знижка»**, which opens the inline form. A **Cancelled** row has no key at all:
  `GrantDiscount` refuses that status (`platform.subscription.invalid_transition`), and offering an action
  that can only fail is the #2520 defect.

### Inline form (per row)

Opens under its own row, not as a dialog — the operator is comparing this subject against the rest of the
ledger, and taking the list away to type three fields is the wrong trade (privacy queue, same call).

- **Відсоток** — 1–100, `inputmode="numeric"`. Prefilled `100`: the comp is the case this surface exists
  for, and a partner rate is the rarer one.
- **Причина** — free text, required by the domain (`platform.subscription.discount_reason_required`) and
  shown on the row afterwards.
- **Періодів** — optional; empty means indefinite, which is what a related-party comp is. Stated in help
  text, because "leave blank for forever" is not guessable.
- **Dock: «Скасувати» · «Надати»** (primary). Both disabled while the mutation is in flight.

**Replacing, not stacking.** `GrantDiscount` overwrites any existing discount. On a row that already has
one the form says so («Замінить чинну знижку») — the aggregate is the authority and the surface must not
imply an add.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8.

- **empty** — no subscriptions exist at all (a fresh platform). «Ще немає жодної підписки», no call to
  action: a subscription is created by a subject buying one, never by an operator here.
- **mutation failure** — the domain's dot-namespaced key, localized, **inside the form**, above its dock;
  the form keeps what was typed so the operator can fix the percent rather than retype the reason. Not at
  the top of the page: a row opened far down a 200-row ledger would put the refusal off-screen, and the
  form would simply appear to do nothing.
- **error** — a failed READ is distinct from `empty`, and the empty copy is suppressed while it shows.
  Both leave the list with no rows, and «Ще немає жодної підписки» is then a false statement made to the
  one person who would act on it.
- **permission-denied** — a signed-in Host reaching the route. Same reasoning and same back-link as both
  siblings: the platform, not the studio, owns these subscriptions — and a Host who could comp their own
  studio's subscription is the authorization twin of the missing `TenantId` (DEC-075).

  Same router reasoning: `[Authorize]` + an in-page `IPlatformAdminGate` check in `OnInitializedAsync`,
  not a route-level policy — a failing `[Authorize(Policy = …)]` falls through to `/error/403` before this
  state can render.

## Behaviour

- **Data** — `ListSubscriptionsQuery`, one page, no pagination, bounded at 200. FlowOS sells one paid tier
  to a subject count that is small by construction (DEC-093); when it is not, that bound is where
  pagination gets added, not a filter row bolted on now.
- **The bound announces itself.** The rows it drops are the oldest-**started** ones, which is exactly
  where a long-standing partner comp lives — so the count line ends «показано перші 200, є ще» rather
  than reporting the truncated count as the total. A silent cap on this surface contradicts its own
  argument: a comp nobody can see is a cost nobody can stop.
- **Sort** — discounted rows first (by percent desc, then label), then the rest by label. Not by date: the
  question is «хто зараз на знижці», which no date answers.
- **Responsive** — one column at every width; the discount line drops under the label below 640px. Action
  keys are ≥44px hit areas.
- **After granting**, the row re-renders in place with its new discount line and moves into «Зі знижкою» on
  the next load. No toast: the line appearing *is* the feedback, and it is where the operator is looking.

## Discrepancies / backlog

- **No «зняти знижку».** `Subscription.RemoveDiscount` exists in the domain but has no Application command,
  so there is nothing for a key here to call — building one would be a new command, not a caller for an
  existing handler, which is what #4571 is. A 1% discount is the workaround-shaped answer and a bad one;
  the honest fix is a `RemoveSubscriptionDiscountCommand` — filed as #4575.
- **No subject search.** With the ledger bounded at 200 rows the browser's own find is enough; a search
  field would be the first piece of a management console this surface should not become.
- **No charge, refund, or status action.** Everything else about a subscription is the billing lifecycle's
  own (scheduler, callbacks), and an operator key that mutated status by hand would compete with it.
