# Membership plans (`/admin/memberships/plans`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/memberships/plans` — **a redirect, not a screen**. The plan forms (`/admin/memberships/plans/new`, `/admin/memberships/plans/{PlanId:guid}/edit`) are their own route — a create/edit surface is a form, and a form is not folded (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Memberships/MembershipPlansListPage.razor` (a redirect: `OnInitialized` → `/settings?active=membership-plans`, `SettingsDeepLinks.MembershipPlansRoute`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the catalogue is a **settings category**, not a page |
| **Canon** | [`../../../settings/spec.md`](../../../settings/spec.md) → «Простір → Абонементи» · page-canon §6 rule C |
| **Status** | #3731 built it as a feed cell; #6267 made it the «Види» sub-view of «Абонементи»; **#6955 (epic #6941) moved it to settings** — a catalogue of what a studio OFFERS lives in settings, what it ISSUED stays in the feed. |

## What this route is

**Nothing renders here.** `/admin/memberships/plans` redirects to **«Простір → Абонементи»** (`/settings?active=membership-plans`) — the studio's sellable `MembershipPlan` catalogue. Distinct from the **«Абонементи»** feed cell, which lists memberships already *issued* to clients from a plan: a plan is the offer, a membership is one purchase of it. Two older ways in resolve to the same place: `?group=membership-plans` and `?group=memberships&view=plans` (see [`me/feed/spec.md`](../../../me/feed/spec.md) → «Абонементи»).

## The category — `MembershipPlansSettingsBody`

`MembershipPlanDto` carries a name, a visit count (or unlimited flag), a validity-day span, a price and an active flag — and not one timestamp, so the list has no clock and no period.

- **Add-row on top** — «Новий вид абонемента» → `/admin/memberships/plans/new`; it stays reachable with an empty catalogue, under a one-line empty message.
- **One drill-in row per plan** → `/admin/memberships/plans/{id}/edit`: the name as the title, `visits · validity · price` as the detail (the price written the storefront's way, «1200 ₴» — the same plan reads that on `/s/{slug}`), the plan's own `membership` glyph.
- **Order:** active plans first, then withdrawn ones, alphabetical within each half. A withdrawn plan carries a «Знято з продажу» eyebrow. (The feed cell ordered by attention, withdrawn first; a settings list reads best with what is on sale first.)
- **Loads the whole catalogue** (`GetMembershipPlansQuery(ActiveOnly: false)`, unpaged — a studio authors a handful of plans), so a withdrawn plan can be re-activated from its form.
- **States:** loading skeleton · empty · ready · error with retry (`FlowErrorState`). The body saves nothing itself — each row is a link — so there is no dock.
- **Host only**, in the «Простір» section; not Pro-gated (selling memberships is core M5 commerce).

| Capability | Where |
|---|---|
| list plans, active or withdrawn | the category's rows |
| create a plan | the add-row → `/admin/memberships/plans/new` |
| edit a plan | the row → `/admin/memberships/plans/{id}/edit` |
| activate / withdraw a plan | a **Status** segmented field on the edit form (`SetMembershipPlanActiveCommand`) |
| back from the form | the form's parent link and its post-save navigation both return to `/settings?active=membership-plans` |

## «Новий вид абонемента» — live card from 1024 px (D52-M2, #9665 layer 4)

`/admin/memberships/plans/new` (and `…/{id}/edit`) is column 760 plus a live card at its right (`Summary` slot, content `FlowLiveCard`); below 1024 px there is no card. The card's title is the plan's name («Новий вид абонемента» in grey until typed); the rows are **Занять · Термін · Ціна · Доступний для** (visits or «Безліміт»; «N дн.»; «N ₴»; «Групові заняття» / «Групові та індивідуальні заняття» by the «Індивідуальні заняття» switch), «ще не обрано» in grey until entered, updated on every field. The Forbidden state has no card.

## Head of the list

Board `MembershipPlans`: the space's plate (phone only), «‹ МЕНЮ», the title — `MenuPageHead`, the head of «Сторінки» (#13598).

## Discrepancies / backlog

- Withdrawing a plan does **not** revoke memberships already issued from it (`MembershipPlan.Deactivate`, by design) — the row's status label speaks only to future sale, never to what clients already hold.
