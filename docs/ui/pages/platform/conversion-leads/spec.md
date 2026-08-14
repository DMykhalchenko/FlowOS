# Conversion lead queue (`/platform/conversion-leads`) — page spec

| field | value |
|---|---|
| **Route** | `/platform/conversion-leads` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Conversion/ConversionLeadsPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page `AuthorizationPolicies.PlatformAdmin` check — `PlatformOwner`/`PlatformAdmin` only, **never** `Host`. Not a route attribute; see *Required states* |
| **Archetype** | Tenant-Desktop — a work queue, flat divided rows. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) (page-canon §8a; sibling: [`../privacy-requests/spec.md`](../privacy-requests/spec.md)) |
| **Status** | spec-done |

## Purpose

A `ConversionLead` is a public, unauthenticated visitor's contact — someone in a city where FlowOS has no
studio yet, captured by the locale-density conversion form (#2635). Until #4076 the aggregate carried no
state at all: no status, no way to say "we got in touch," no screen. The only trace an operator ever saw
was one arrival email, so a lead who never got a reply was a real loss with nothing to catch it (ruling on
#3922). This page is the terminal state's other half — a place an operator marks a lead answered or
dismissed, so the row stops reading as open work.

**No re-alert sweep exists yet, and that is a deliberate ruling, not an oversight** (#4076 DoD). A privacy
request is bound to a GDPR deadline; a conversion lead is not, and pushing every unanswered lead onto the
same six-hourly cadence as a legal obligation would be inventing urgency the product has no evidence for.
If a sweep is added later it reuses `PlatformAdminAlerter` and the #3915 correlation-window shape — not a
second mechanism — and picks its own cadence rather than inheriting the privacy queue's.

## Why this is not a feed cell

Same reasoning as its sibling [`/platform/privacy-requests`](../privacy-requests/spec.md): `PlatformAdmin`
is authorization, not a facet, so there is no shell in the Стрічка ring to put this cell in (DEC-075).

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · flat
divided rows · two plain action keys per row (no **Form** — unlike the privacy queue's resolve step,
neither action here takes free text). No **Plate**, no card-fills, no filter pills, no Inspector, no table.

- **Header** — «Ліди» + a muted count line: «N неопрацьованих».
- **One section.** Unlike the privacy queue there is no «Закриті» tail here — a lead has no legal
  deadline to audit against, and once answered or dismissed it drops off this screen entirely. Losing a
  lead's terminal state is not a compliance gap the way losing a privacy resolution would be.
- **Flat divided rows**, hairline `--line` divider, no card border, no `flow-panel`.
- **Age line** — «3 дні» since submission. No overdue treatment — see *Purpose*: there is no deadline to
  measure against.

### Row anatomy

```
[ Оксана Ковальчук · Львів · йога        3 дні   oksana@example.com   Відповіли  Пропустити ]
[ Ігор Бондар · Одеса                    9 днів  (без дисципліни)     igor@example.com  …    ]
```

- **Name + city (+ discipline if given)** on the first line — what an operator needs to judge the lead
  before opening their inbox. Discipline is omitted when the lead didn't give one, not shown as an empty
  field.
- **Email is load-bearing**, same rule as the privacy queue's subject line — it is the one thing that
  says who to write back to. Never truncated; wraps under 640px.
- **Two row-level actions, not a form.** «Відповіли» (primary) and «Пропустити» (secondary) act
  immediately — there is no note field, unlike the privacy queue's rejection reason, because neither
  action here owes the lead an explanation the way refusing a GDPR request does. A confirmation the
  operator can undo by mistake is the wrong trade for a two-key row; there is nothing to type.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8.

- **empty** — no unanswered leads. The *good* state: «Немає неопрацьованих лідів», no call to action.
- **permission-denied** — a signed-in Host reaching the route. Same reasoning and same back-link as
  `/platform/privacy-requests`: the platform, not the studio, owns these leads (a lead names no tenant —
  `ConversionLead` is deliberately actor-less and tenant-less, see the aggregate's own comment).

  Same router reasoning as the privacy queue: `[Authorize]` + an in-page
  `IPlatformAdminGate` check in `OnInitializedAsync`, not a route-level policy — a failing
  `[Authorize(Policy = …)]` would fall through to `/error/403` before this state could render.

## Behaviour

- **Data** — `GetUnansweredConversionLeadsQuery`. One page, no pagination, bounded at 200 — a public form
  is rare enough that this is the whole surface (mirrors the privacy queue's bound).
- **Responsive** — one column at every width; the email drops to its own line under 640px. Actions are
  ≥44px hit areas.
- **After acting**, the row leaves the list — there is no closed tail to move into (see *Component
  inventory*). No toast: the row disappearing *is* the feedback, and it is where the operator is already
  looking.

## Discrepancies / backlog

- **No re-alert sweep** (see *Purpose*) — the DoD-required ruling, not a gap awaiting a fix.
- **No note on dismiss.** If a future need arises to record *why* a lead was skipped, that is a new
  decision, not an oversight here — see the row-action reasoning above.
