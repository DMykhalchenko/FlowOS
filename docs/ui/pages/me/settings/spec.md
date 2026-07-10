# My settings (`/me/settings`) — page spec

| field | value |
|---|---|
| **Route** | `/me/settings` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/SettingsPage.razor` |
| **Layout** | **MainLayout** — explicit `@layout MainLayout` override (this page opts *out* of `Student/_Imports.razor`'s default `StudentMeLayout`), matching page-canon §8's layout matrix note that settings pages override to `MainLayout`. |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the canon **editing surface**: full-width ring (component-canon §6a, same law as the feed ring) over the active category's inline body; wide breakpoint (≥880px) is a master-detail (`FlowMasterDetail`, §6b). No Save/Guide/Close dock — each row saves itself inline. |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-IA-NAV-001 (onboarding gate, page-canon §5) |
| **Status** | live — matches the #2132 ratified design |

## Purpose

The Account/settings surface reached via the top-bar gear (page-canon §5a). **Ratified IA note (2026-07-02, still true):** there is **no** cross-facet shared settings-drum shell — `/practitioner/settings/*`, `/admin/settings/*`, and `/me/settings` are each independent standalone pages with their own `@page` route, not additional cells on one shared route. They do, however, all render the same `SettingsShell` component (the ring + master-detail), so the *visual* surface is shared even though the routes remain separate. Full cross-facet route unification is tracked separately as **#1890**.

It also implements the **hard onboarding gate** (page-canon §5): a fresh Student lands here with only «Дисципліни» unlocked until disciplines are saved.

**Ratified design (smith, 2026-07-07, #2132) — this is the live behaviour, not a target.** The group selector is a **ring** (`SettingsShell`/`FlowRing Variant="Settings"`, component-canon §6a — flush symmetric padding, side-fade, full-width on desktop), not a flat tab strip. The active group's content is **line-rows** (title · subtitle · inline action), no full-width buttons, **no Save/Guide/Close dock** — each row saves itself inline. Live tab set for this role: **Безпека · Роль і студії** *(only for `IsInRole(Teacher)`)* **· Дисципліни · Оплата** *(only if payment methods are stored — never true live yet, see Behaviour)* **· Сповіщення · Приватність**. **Вигляд lives in the header only** (page-canon §1) — there is no ring category for it. **Практика and Контент-хаб are removed entirely** — not link-out rows, just absent from the category list and the render switch. Wide (≥880px): master-detail (full-width ring above, group list | detail pane below) via `FlowMasterDetail` (component-canon §6b). «Сповіщення» renders live as `NotificationsSettingsBody` (#2143 — reuses the Notifications module's existing domain/application layer; empty state here, since no notification type addresses the Student facet end to end yet). «Приватність» still renders `SettingsStubBody` — no backing domain/application code yet (see Discrepancies).

## Component inventory

`SettingsShell` (`FlowRing Variant="Settings"` + `FlowMasterDetail`, the shared ring shell also used by `/practitioner/settings` and `/admin/settings`) · `SecuritySettingsBody` (`security`) · `RolesSettingsBody` (`role`, Teacher-only) · `DisciplineChips` + an inline hard-gate guide banner (local SVG glyph + localized text, rendered directly in the page's `disciplines` case — not a shared `ShellDockState` Guide strip) + a `FlowButton` save row (`disciplines`) · `NotificationsSettingsBody` (`notifications` — **new, #2143**) · `SettingsStubBody` ×2 (`payments` — guarded, `privacy`). There is no dock, no `SettingsCategoryDrum`, and no Practice/Content-Hub link-out rows — all retired from this page along with `AppearanceSettingsBody` (deleted, #2312).

## Behaviour

- `RefreshCategories()` builds the ring dynamically: **Security** always; **Role & studios** only when the caller `IsInRole(Teacher)`; **Disciplines** always; **Payments** only when `_hasStoredPaymentMethods` holds; **Notifications** and **Privacy** always.
- **Оплата (implemented #2272/DEC-067):** added to the ring only when `_hasStoredPaymentMethods` holds, and the render branch itself is also guarded (`case "payments" when _hasStoredPaymentMethods`) so a crafted `?active=payments` query string can't bypass the ring and render the panel anyway. Currently a local constant hardcoded `false` — no `StoredPaymentMethod` persistence exists yet, and there is deliberately no Payments-module read backing it (an initial `HasStoredPaymentMethodsQuery` stub was added and removed as dead code by review — it had no caller). The category therefore never renders live today; the conditional wiring and its `SettingsStubBody` placeholder body exist so the ring/switch shape doesn't need to change once #2296 ships a real read to replace the constant.
- **Hard gate**: if `ShellGate.HardGateActive` (no disciplines saved yet), `OnInitialized` forces the active category to `disciplines`, and `RefreshCategories` marks every other category `Locked: true` (shown inert in the ring and disabled in the master list, per page-canon §5 — not hidden). There is no dock, so there is no Close key to disable.
- Selecting a category is blocked entirely while the hard gate is active, except for `disciplines` itself (`SelectCategory`).
- The `disciplines` category shows an inline guide banner only while the hard gate is active, then `DisciplineChips` (chip toggle, `Error` param) and a save row (`FlowButton`, disabled when nothing selected or already saving, labelled "Save" vs. "Save and activate" depending on hard-gate state). Toggling a chip (`Toggle`) updates `_selected` and re-runs `RefreshCategories` (drives the category's `Filled` indicator).
- Saving disciplines (`SubmitDisciplinesAsync`) calls `StudentClient.SetDisciplinePreferencesAsync`, marks the onboarding gate complete (`Gate.MarkComplete()`), and navigates to `/me/feed`. A thrown `InvalidOperationException` is caught and surfaced via `_error` into `DisciplineChips`'s `Error` param; the component stays on-screen, editable.
- No dock lifecycle to dispose — the page has no `IDisposable`/dock-unsubscribe code at all; the previous dock-based surface is gone, not just re-armed differently.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| hard gate (first-run, no disciplines saved) | Every category but Disciplines locked (inert in the ring, disabled in the master list) — page-canon §5's documented first-run behaviour. No dock exists, so there is no Close key to disable. |
| validation failure (disciplines save) | `InvalidOperationException.Message` surfaced via `DisciplineChips`'s `Error` parameter — inline, per component-canon's "per-field, inline" validation law. |
| mutation pending | `_saving` flag guards double-submit on the disciplines save path only (the only category with a real save handler). |
| other categories (security/role/payments/notifications/privacy) | **No page-level loading/error/success state at all** — each renders its own body component (`SecuritySettingsBody` etc.), whose own states aren't covered by this pass (component-level, tracked separately). |

## Discrepancies / backlog

- **Duplicate entry points — resolved (#1890, confirmed live in #2312).** `/account/settings/security` is now a pure deep-link-fallback redirect into this ring's `security` category (forwarding its query string — see `../../account/settings/security/spec.md`), not a second render surface. `/account/settings/appearance` and `AppearanceSettingsBody` were deleted outright (#2312) — Вигляд lives only in the header now (decision #2132), there is no settings-ring category for it to redirect into.
- **Practice/Content Hub removal — confirmed live.** Both are fully absent from `_categories` and the render switch, not merely demoted to link-outs — the prior "four render inline, two redirect" inconsistency this drum used to have no longer exists on this page.
- **«Сповіщення» shipped (#2143)** — `NotificationsSettingsBody` reuses the Notifications module's existing `NotificationPreference` domain/application code (built earlier for `/admin/notifications/preferences`); no new commands/queries were needed. Renders empty here because no notification type is wired for the Student facet yet — `_types` resolves per-role, not hardcoded to this page.
- **«Приватність» has no backing domain/application code** — still renders `SettingsStubBody`. Tracked as #2144, open.
