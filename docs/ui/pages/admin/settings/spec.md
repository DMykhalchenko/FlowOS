# Admin settings hub (`/admin/settings`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/SettingsPage.razor` |
| **Layout** | `AdminDisciplineGateLayout` (folder default from `Admin/_Imports.razor`) — but that layout has **zero chrome of its own**: it nests `@layout MainLayout` and either renders `@Body` unchanged or redirects to `/admin/settings/disciplines` if the tenant's discipline gate is active. So visually this page renders inside plain `MainLayout` chrome (top-bar + floating nav-dock); the gate is a redirect check, not a different shell. |
| **Auth** | staff (`[Authorize(Policy = StudioStaff)]`, inherited from `Admin/_Imports.razor`) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The Admin → Налаштування hub: a static list of settings sections the studio staff can jump into. Reached via the gear in the top-bar.

**Ratified design (smith, 2026-07-07, #2132) — supersedes the static card-grid direction below.** The settings groups are a **ring** (same law as the feed ring, component-canon §6a), not a card grid. Active group's content is **line-rows** (title · subtitle · inline action), no full-width buttons, no dock. Target tab set for Host: **Безпека · Роль і студії · Студія · Дисципліни · Telegram · Платіжна система · Підписка · Сповіщення · Приватність**. Вигляд + Вийти move to the header. Wide (≥880px): master-detail (`FlowMasterDetail`, component-canon §6b). «Підписка» stays an honest stub by decision (#2142, 2026-07-10) — no pricing/billing-cycle/processor decision exists yet in `docs/product/licensing-and-monetization.md` to build real fields against; `SettingsStubBody`'s `Message` param overrides the generic copy with a specific reason ("Paid plans haven't launched yet — studio features are free for now") instead of a vague placeholder. «Сповіщення» (#2143) shipped live — `NotificationsSettingsBody`, empty state for Host since no notification type addresses the studio-staff facet end to end yet. «Приватність» (#2144) shipped live — `PrivacySettingsBody`, minimal GDPR self-service MVP.

**«Платіжна система» (#2141/#2347) shipped live — `PaymentsSettingsBody`.** Per-tenant "bring your own payment provider credential" — one tonal-hairline group per provider (Monobank, LiqPay), the twin of `TelegramSettingsBody`'s connect/disconnect shape (component-canon §1.3/§2/§4a: flat sections, `FlowLineField`, no boxed `.flow-panel` cards). **Not connected:** a credential `FlowLineField` (masked input) + Під'єднати. **Connected:** status line-rows (title · subtitle · inline action) — Стан (Під'єднано), Виплати (`PayoutDestination.MaskedAccountDisplay` only — never a raw IBAN/PAN, INV-PAY-015) with a Змінити/Додати action opening the payout fields — plus Оновити токен (rotate) and Від'єднати (destructive) actions. Disconnect/rotate can be rejected with `payment.provider_disconnect_blocked_pending_payments` while a Pending payment is in flight (INV-PAY-012) — surfaced as an inline error, not a blocked UI. The credential itself (`ProviderCredential.CipherText`) is never rendered anywhere (INV-PAY-010) — the query DTO the body reads from has no field for it.

**Note (2026-07-10, #2143 pass):** the live `Admin/Settings/SettingsPage.razor` has in fact already migrated to the ratified ring (security/role/studio/disciplines/telegram/payments/subscription/notifications/privacy cases all present) — the "Implementation-pending"/card-grid description below is stale relative to the code and predates this pass. Left uncorrected here beyond the Сповіщення line above; a full re-sync of this spec against the live page is its own follow-up, not part of #2143's scope.

## Component inventory (current — pending live migration)

`flow-admin-page` shell (eyebrow + `<h1>`) + a card grid (`settings-grid`), each card a plain link (`flow-panel settings-card`) with a `FlowIcon`, title, and description. No form, no data fetch — `Sections` is a static in-memory list. **Retired** per the ratified design above.

**Target inventory:** the feed ring component + `FlowMasterDetail` (both from #2130) hosting the existing Studio/Telegram/Disciplines bodies plus Security/Roles (currently missing from this hub entirely, see Discrepancies) and the four new stub sections.

## Behaviour

Renders two cards from a hardcoded list: **Студія** (`/admin/settings/studio`) and **Telegram** (`/admin/settings/telegram`). No loading, no mutation — this page has no async dependency at all. **Retired** per the ratified design; live removal pending.

## Required states (page-canon §8)

None of the table's states apply — no data fetch, no mutation, no gate check of its own (the gate check lives in the layout, not this component). The only "state" is the static card list.

## Discrepancies / backlog

- **`/admin/settings/disciplines` is not listed as a card here.** The `Sections` list in code has exactly two entries (Studio, Telegram) — disciplines settings has no discoverable link from this hub. It's reachable only via (a) the hard-gate redirect when disciplines are unset, or (b) a direct URL. Its own `DisciplineGate`'s `CloseTarget` points back to `/admin/settings`, so a user who reaches it via direct URL (gate not active) has a way back here, but no way *forward* from here into it. **Resolved by the ratified design** — Дисципліни is a first-class ring tab.
- Compare with `/account/settings` pattern (`/me/settings` hub) if one exists — for consistency of "settings hub lists all its children" as a convention. **Resolved by the ratified design** — all three roles now share the same ring/line-row pattern.
- **Security/Roles have no live implementation reachable from this hub today** — the ratified tab list adds them, but there's no existing `SecuritySettingsBody`/`RolesSettingsBody` wiring for the Admin/Host facet yet (those exist for Student today). Needs checking during live migration, not assumed here.
- **Live page not yet migrated to the ratified ring design** (#2132) — depends on the shared ring/master-detail components from #2130/#2131's implementation, tracked as a follow-up.
