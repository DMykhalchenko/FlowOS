# Plan comparison / upgrade (`/admin/settings/billing/plans`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings/billing/plans` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/Billing/PlanComparisonPage.razor` |
| **Layout** | Admin (auth inherited from `Admin/_Imports.razor` — `[Authorize(Policy = StudioStaff)]`) |
| **Auth** | auth (StudioStaff/Host) — the billing surface is StudioOwner-only in the full build (`billing-subscription-ux.md` §Billing Account); the scaffold inherits the admin StudioStaff policy |
| **Archetype** | Admin (tablet/laptop-first, must not break mobile) |
| **Mockup** | `./mockup.html` *(to author — the full capabilities × plans grid; the scaffold below ships first)* |
| **Эталон** | TRC-BILLING-001 → `docs/ui/blueprints/packaging-pricing-entitlement-ux.md` (capabilities × plans) · `docs/ui/blueprints/billing-subscription-ux.md` |
| **Status** | **scaffolded (#3183)** — honest interim (Pro feature list + «coming soon»); full plan grid + checkout pending #3180/#3184 |

## Purpose

The **in-app upgrade destination**: the capabilities × plans comparison a non-Pro studio reaches when it wants to unlock a Pro feature. This is the single surface every "Upgrade to unlock" path lands on — the in-ring **«Розблокувати Pro»** assist row (below), a locked-feature affordance, and Studio Settings → Billing.

It is the read-only *"here is what Pro gives you, and how to get it"* surface. It is **not** the billing account (payment method, invoices, cancellation) — that is `/admin/settings/billing` (#3184) and depends on the billing lifecycle (#3180). This page depends only on the shipped entitlement query (`IProEntitlementQuery`, #3179): it needs to know the subject's current plan to mark it, nothing lifecycle-driven.

Blueprint: *"The product describes plans on a comparison surface (capabilities × plans) used both publicly (marketing) and in-app (upgrade)"* (`packaging-pricing-entitlement-ux.md` §Pricing). This spec covers the **in-app** instance; a public marketing instance may reuse the same component under a `[AllowAnonymous]` landing route later.

## The show-but-gate contract (owner ruling, Danylo 2026-07-21)

The non-Pro experience is **show-but-gate, never hidden, never a dead 403** (`packaging-pricing-entitlement-ux.md` §Locked/Unavailable Feature UI States). For FlowOS's ring-of-cells IA specifically, the owner ruled **"in-ring Unlock-Pro affordance"**:

- **Per-feature Pro cells stay ABSENT from the ring** for a non-Pro studio (Shop's «Товари»/«Замовлення» #3181, Gamification's «Досягнення» #3182) — the ring is *"commitments you have"*, and a cell you cannot act on is not a commitment. This is already shipped and is **not** reworked.
- Instead, one persistent **«🔒 Розблокувати Pro»** **assist row** appears in the ring for a non-Pro studio, → this page. It is a canonical **assist row** (`component-canon.md` §6a — a suggested action marked by its title's `--take` colour, sitting inline in the stream), **not** a new component and **not** a dead per-feature cell. It names what Pro unlocks (Магазин · Досягнення …) and carries the forward-nav to this comparison.

This satisfies the blueprint's *"the path to unlock is discoverable"* while keeping the ring honest (zero dead cells). The precedent for "shown, not hidden — lock glyph in the drum" is the first-run disciplines hard-gate (`page-canon.md` §First-run); this is the entitlement analogue on a different axis.

## Component inventory

Composes (closed vocabulary — `component-canon.md`): **Header** (title + back to Settings) · **Plate**-tier plan cards or a capabilities × plans table (Admin archetype allows a wider comparison layout; on mobile it collapses to stacked per-plan cards). The **current plan** is marked (badge, not colour alone — `packaging:35` icon+text). Each higher plan card carries **one** primary action — «Порівняти» is passive; the CTA is the upgrade trigger.

No bespoke pattern: the comparison is a table/card grid, the CTA follows the button law, and the surface lives inside the Admin settings shell.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| loading | Skeleton matching the plan-card grid (zero layout shift) |
| ready (non-Pro) | Plans shown; current (free/core) plan marked; higher plans carry «Upgrade to unlock» CTA |
| ready (already Pro) | Same comparison; the studio's active plan is marked as current; no upgrade CTA on it (downgrade/manage is #3184, not here) |
| permission-denied | Non-StudioOwner reaching the route → the standard admin access panel (billing is StudioOwner-only) |
| error | `FlowErrorState` with retry (plan catalogue load failed) |
| **upgrade action** | **BLOCKED on #3180** — the actual purchase/checkout + entitlement refresh is the billing lifecycle (#3180) + upgrade/downgrade flows (#3184). Until then the CTA routes to a clearly-marked "coming soon"/contact placeholder, **never** a fake charge. Icon+text, honest about being not-yet-live. |

## Behaviour

- **Primary action:** the upgrade CTA on a higher plan. Its *destination* (checkout) is #3180/#3184; this page owns the comparison + the CTA affordance, not the payment.
- **Entitlement-aware:** reads the subject's current plan via `IProEntitlementQuery` (studio tenant) to mark "current" and to decide which cards show an upgrade CTA. Server-authoritative; the UI never infers plan from a local result (`billing-subscription-ux.md:39`).
- **Data dependency:** a plan catalogue (capabilities × plans). Concrete plan names/prices are **out of scope of the blueprint** (`packaging:8`) and must come from config/an owner-provided catalogue, not hardcoded here.
- **Responsive:** wide = capabilities × plans table (columns = plans); narrow = stacked per-plan cards, current plan first. Mobile-first; the Admin archetype must not break at 390px.

## Scope boundaries (what this page is NOT)

- **Not the billing account** (`/admin/settings/billing`, #3184): payment method, invoice history, cancellation.
- **Not the lifecycle states**: Trial countdown, Past-due grace, Suspended read-only, Cancelled "active until <date>", Limit-reached meters — all need live subscription server-state (#3180, unbuilt). They render on the billing account / the gated features themselves, not on this comparison surface. Tracked as separate #3183 slices behind #3180.
- **Not the security boundary**: entitlement is enforced server-side (the Shop/Gamification endpoint filters, #3181/#3182). This surface is discovery + affordance only.

## Discrepancies / backlog

- **#3183** — page + mockup to build (this spec is the spec-first artifact). The in-ring «Розблокувати Pro» assist row is additive to `FeedGroupPolicy`/`DefaultActiveFeedStore`; sequence it **after** #3182 merges to avoid a shared-file collision.
- **#3180** — the upgrade CTA cannot complete a real purchase until the billing lifecycle exists; the CTA is an honest placeholder until then.
- **#3184** — billing account (manage/cancel/invoices) and the downgrade flow are a sibling surface, not this one.
- **Public marketing instance** — the same capabilities × plans component may later back a `[AllowAnonymous]` landing route; keep the comparison rendering reusable.
