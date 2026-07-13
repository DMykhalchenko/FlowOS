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

**Ratified design (smith, 2026-07-07, #2132; amended #2609, #2564) — shipped; it superseded the original static card-grid direction, now retired in code.** The settings groups are a **ring** (same law as the feed ring, component-canon §6a), not a card grid. Active group's content is **line-rows** (title · subtitle · inline action), no full-width buttons, no dock. Target tab set for Host: **Безпека · Роль і студії · Студія · Простори · Дисципліни · Telegram · Платіжна система · Підписка · Сповіщення · Вигляд · Приватність**. **Вигляд returned here #2609** (reverses #2132's original "moves out of settings entirely, into the header" — the header is now bell + one account-menu trigger, so a header quick-toggle would itself be the second control surface #2132 argued against); **Вийти** stays out of settings, in the header's account menu. **«Простори» (#2564)** is a documented link out to `/practitioner/venues` (space create/edit/retire — the same shape as «Роль і студії»'s Collaborations link, #2325: an ongoing management surface stays its own dedicated route, and the settings category is only its entry point) — not folded inline as line-rows, since a hall's rich edit sheet (photo, capacity slider, equipment tags) doesn't fit the ring's line-row law. It replaces the calendar's retired `cal-nav-link` (`docs/ui/pages/calendar/spec.md`) as the in-app entry point to hall management. Wide (≥880px): master-detail (`FlowMasterDetail`, component-canon §6b). «Підписка» stays an honest stub by decision (#2142, 2026-07-10) — no pricing/billing-cycle/processor decision exists yet in `docs/product/licensing-and-monetization.md` to build real fields against; `SettingsStubBody`'s `Message` param overrides the generic copy with a specific reason ("Paid plans haven't launched yet — studio features are free for now") instead of a vague placeholder. «Сповіщення» (#2143) shipped live — `NotificationsSettingsBody`, empty state for Host since no notification type addresses the studio-staff facet end to end yet. «Приватність» (#2144) shipped live — `PrivacySettingsBody`, minimal GDPR self-service MVP.

**«Платіжна система» (#2141/#2347) shipped live — `PaymentsSettingsBody`.** Per-tenant "bring your own payment provider credential" — one tonal-hairline group per provider (Monobank, LiqPay), the twin of `TelegramSettingsBody`'s connect/disconnect shape (component-canon §1.3/§2/§4a: flat sections, `FlowLineField`, no boxed `.flow-panel` cards). **Not connected:** a credential `FlowLineField` (masked input) + Під'єднати. **Connected:** status line-rows (title · subtitle · inline action) — Стан (Під'єднано), Виплати (`PayoutDestination.MaskedAccountDisplay` only — never a raw IBAN/PAN, INV-PAY-015) with a Змінити/Додати action opening the payout fields — plus Оновити токен (rotate) and Від'єднати (destructive) actions. Disconnect/rotate can be rejected with `payment.provider_disconnect_blocked_pending_payments` while a Pending payment is in flight (INV-PAY-012) — surfaced as an inline error, not a blocked UI. The credential itself (`ProviderCredential.CipherText`) is never rendered anywhere (INV-PAY-010) — the query DTO the body reads from has no field for it.

## Component inventory

`SettingsShell` (the ratified #2132 surface: FlowRing + `FlowMasterDetail`) hosting one body per category — `SecuritySettingsBody` · `RolesSettingsBody` · `StudioSettingsBody` · `SpacesSettingsBody` (Простори, #2564 — a single `AssistRow` link to `/practitioner/venues`, not an inline list) · `AdminDisciplinesSettingsBody` · `TelegramSettingsBody` · `PaymentsSettingsBody` · `SettingsStubBody` (Підписка) · `NotificationsSettingsBody` · `PrivacySettingsBody`. The retired card grid (`settings-grid` / `flow-panel settings-card`) is gone.

## Behaviour

Nine ring categories, switched client-side (`_active`, deep-linkable via `?active=`); the active one renders its body inline. Default tab is `studio`, or `disciplines` when the hard discipline gate is active. No page-level data fetch — each body owns its own loading and mutation.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| **initial loading (#2453)** | The hub **does** have one page-level fetch after all: the discipline hard-gate check (`AdminDisciplineGateState` → `IStudioSettingsClient`). Until it resolves, the page renders a `FlowSkeleton` and **no settings body is mounted** — deliberately, not incidentally: the gate query and a body's own load would otherwise run concurrently on the same circuit-scoped EF DbContext and crash the page (#2453). Holding the shell back serialises them by construction, and stops a hard-gated host from briefly seeing the studio body before being forced onto «disciplines». |
| loaded | The ring + the active category's body. |

Beyond that the hub has no mutation of its own; empty / error states belong to each settings body.

## Discrepancies / backlog

- ~~**The Студія tab still rendered the retired form dock** (Закрити / Довідка / Зберегти).~~ **RESOLVED (#2648).** `StudioSettingsBody` kept `ShellDockState` long after the ratified design removed it, so it was the one category on this page that still asked you to press «Зберегти» — and the one where navigating away lost what you had typed, while its own neighbours (the provider switches beside it, Приватність, Сповіщення) all saved inline. Every row now commits itself on the change that leaves it. The dock's «Довідка» panel is gone with it, and its text survives as a **subtitle under each section head** (`.ssb-grp-sub`) — read where it applies, instead of behind a key you had to know to press.
- ~~**A phone number the domain refuses killed the circuit.**~~ **RESOLVED (#2648).** `Tenant.UpdateStudioSettings` throws `tenant.invalid_telephone`, and the body caught exactly two codes — the GBP url and the timezone. So an invalid phone raised no error: it hit the `<ErrorBoundary>` and took the page down (the #2453 class), and no resource string even existed to render if it had been caught. **Found by typing one into the live app** — the suite was green, the build was green, and the page was dead. Now an inline field error, with a generic catch beneath it so the *next* rule the domain adds cannot crash the surface either.

- ~~**`/admin/settings/disciplines` is not listed as a card here.** The `Sections` list in code has exactly two entries (Studio, Telegram) — disciplines settings has no discoverable link from this hub.~~ **RESOLVED (#2132)** — the hub has nine ring categories, disciplines among them, verified `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/SettingsPage.razor:76-87` (canon-rot sweep #2449).
- Compare with `/account/settings` pattern (`/me/settings` hub) if one exists — for consistency of "settings hub lists all its children" as a convention. **Resolved by the ratified design** — all three roles now share the same ring/line-row pattern.
- ~~**Security/Roles have no live implementation reachable from this hub today** — the ratified tab list adds them, but there's no existing `SecuritySettingsBody`/`RolesSettingsBody` wiring for the Admin/Host facet yet.~~ **RESOLVED (#2132)** — both are wired as ring tabs (`SettingsPage.razor:26-31`) and their bodies exist at `src/Web/FlowOS.Web/Components/Shared/Settings/{SecuritySettingsBody,RolesSettingsBody}.razor` (canon-rot sweep #2449).
- ~~**Live page not yet migrated to the ratified ring design** (#2132) — depends on the shared ring/master-detail components from #2130/#2131's implementation, tracked as a follow-up.~~ **RESOLVED (#2132)** — the page renders `SettingsShell` (FlowRing + `FlowMasterDetail`), verified `SettingsPage.razor:23` (canon-rot sweep #2449).
