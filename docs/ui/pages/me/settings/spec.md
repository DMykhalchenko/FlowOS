# My settings (`/me/settings`) — page spec

| field | value |
|---|---|
| **Route** | `/me/settings` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/SettingsPage.razor` |
| **Layout** | **MainLayout** — explicit `@layout MainLayout` override (this page opts *out* of `Student/_Imports.razor`'s default `StudentMeLayout`), matching page-canon §8's layout matrix note that settings pages override to `MainLayout`. |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the canon **editing surface** (component-canon §4a: drum + contextual dock + Guide). |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-IA-NAV-001 (onboarding gate, page-canon §5) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The Account/settings surface reached via the top-bar gear (page-canon §5a). This is the **only** page in the codebase that actually uses `SettingsCategoryDrum` today. **Ratified IA note (2026-07-02):** there is **no** cross-facet shared settings-drum shell — `/practitioner/settings/*`, `/admin/settings/*`, and `/account/settings/*` are each independent standalone pages with their own `@page` route, not additional cells on this drum. Unifying them into one shell is tracked separately as **#1890** (a future feature, out of scope for this blueprint pass) — this spec documents `/me/settings` exactly as it exists today.

It also implements the **hard onboarding gate** (page-canon §5): a fresh Student lands here with only «Дисципліни» unlocked until disciplines are saved.

**Ratified design (smith, 2026-07-07, #2132) — supersedes the flat-drum + Save/Guide/Close-dock direction below.** The group selector is a **ring** (same law as the feed ring, component-canon §6a — flush symmetric padding, side-fade, full-width on desktop), not a flat tab strip. The active group's content is **line-rows** (title · subtitle · inline action), no full-width buttons, **no Save/Guide/Close dock** — each row saves itself inline. Target tab set for this role: **Безпека · Дисципліни · Оплата** *(only if payment methods are stored)* **· Сповіщення · Приватність · Роль і студії** *(if multi-facet)*. **Вигляд moves to the header** (page-canon §1) and is dropped from this ring; **Контент-хаб is removed** (it's a content destination, not a setting — Teacher's link-out row goes away). Wide (≥880px): master-detail (full-width ring above, group list | detail pane below), reusing `FlowMasterDetail` (component-canon §6b). «Сповіщення» and «Приватність» are **new sections that don't exist in code yet** — this pass stubs them on the ring with a placeholder body; full field design is a follow-up, not this pass's scope (per user direction on #2132).

**Implementation-pending**: `Student/SettingsPage.razor` still renders the old flat `SettingsCategoryDrum` + contextual Save/Guide/Close dock documented below — this pass updates canon (mockup + spec) without touching the live page yet; live migration depends on the shared ring/master-detail components from #2130/#2131's implementation.

## Component inventory (current — pending live migration)

`SettingsCategoryDrum` (the category ring, component-canon §4a) · `SecuritySettingsBody` · `RolesSettingsBody` · `DisciplineChips` · two `settings-linkout` rows (Practice, Content Hub — Teacher-only, navigate away to `/practitioner/settings/practice` and `/practitioner/content` rather than rendering inline) · the shell's contextual dock (`ShellDockState`, replacing the nav-dock while this surface is open, per component-canon §4a) · a Guide strip (`ShellDockState.GuideOpen`). `AppearanceSettingsBody` is **deleted** (#2312) — Вигляд lives in the header only (decision #2132). The rest of this inventory (drum vs. ring, dock, Practice/Content-Hub linkouts) has not been re-verified against the live page since the #2132 ring migration — flagged as a follow-up, not re-audited in this pass.

**Target inventory:** the feed ring component + `FlowMasterDetail` (both from #2130) hosting `SecuritySettingsBody` / `RolesSettingsBody` / `DisciplineChips` (unchanged) plus two new bodies (`NotificationsSettingsBody`, `PrivacySettingsBody` — not yet built, stubbed in the mockup) as inline line-row content, each saving itself (no shared dock).

## Behaviour

- Categories are built dynamically: **Security · Role & studios · Disciplines · Appearance** always; **Practice** and **Content Hub** (as link-out rows, not inline bodies) are added only when the caller `IsInRole(Teacher)`. **Retired** per the ratified design (Appearance and Content Hub both drop out of this list); live removal pending.
- **Оплата (implemented #2272/DEC-067):** added to the ring only when `_hasStoredPaymentMethods` holds, and the render branch itself is also guarded (`case "payments" when _hasStoredPaymentMethods`) so a crafted `?active=payments` query string can't bypass the ring and render the panel anyway. Currently a local constant hardcoded `false` — no `StoredPaymentMethod` persistence exists yet, and there is deliberately no Payments-module read backing it (an initial `HasStoredPaymentMethodsQuery` stub was added and removed as dead code by review — it had no caller). The category therefore never renders live today; the conditional wiring and its `SettingsStubBody` placeholder body exist so the ring/switch shape doesn't need to change once #2296 ships a real read to replace the constant.
- **Hard gate**: if `ShellGate.HardGateActive` (no disciplines saved yet), the active category is forced to `disciplines`, every other category is shown but locked (`Locked: true` on the `SettingsCategory` record — visible with a lock glyph, not hidden, per page-canon §5), and the contextual dock's Close key is disabled. This locked-siblings behaviour is **unchanged** by the ratified design — only the ring's visual law and the removal of the dock/Appearance/Content-Hub change.
- Selecting a category is blocked entirely while the hard gate is active, except for `disciplines` itself.
- The contextual dock (`Dock.Enter`) is re-armed on every category switch: `OnSave` only does real work for the `disciplines` category (`SubmitDisciplinesAsync`); every other category's dock save handler is a no-op `Task.CompletedTask` (see Discrepancies — the dock still shows a save key even when there's nothing to save). **Retired** per the ratified design — the dock itself is removed; each row saves inline instead.
- Saving disciplines calls `StudentClient.SetDisciplinePreferencesAsync`, marks the onboarding gate complete, and navigates to `/me/feed` — the same destination as the dock's Close action.
- Disposes cleanly: unsubscribes from `Dock.Changed` and calls `Dock.Exit()`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| hard gate (first-run, no disciplines saved) | Every category but Disciplines locked (shown + lock glyph, dock Close disabled) — page-canon §5's documented first-run behaviour, implemented faithfully. |
| validation failure (disciplines save) | `InvalidOperationException.Message` surfaced via `DisciplineChips`'s `Error` parameter — inline, per component-canon §4a's "per-field, inline" validation law. |
| mutation pending | `_saving` flag guards double-submit on the disciplines save path only (the only category with a real save handler). |
| other categories (security/role/appearance/practice/contenthub) | **No page-level loading/error/success state at all** — each renders its own body component (`SecuritySettingsBody` etc.), whose own states aren't covered by this pass (component-level, tracked separately). |

## Discrepancies / backlog

- **Dock save key is live even on no-op categories.** Switching to Security/Role/Appearance still arms a dock with a `Save` action bound to `() => Task.CompletedTask` — the key is present and (per `UpdateCanSave`, which only returns `true` for the `disciplines` category) likely disabled, but the *pattern* of always re-arming a save handler even where there's nothing to save is worth a second look against component-canon §4a's "the save key is the lit key" language, which implies a save action that does something.
- **Duplicate entry points — resolved (#1890, confirmed live in #2312).** `/account/settings/security` is now a pure deep-link-fallback redirect into this ring's `security` category (forwarding its query string — see `../../account/settings/security/spec.md`), not a second render surface. `/account/settings/appearance` and `AppearanceSettingsBody` were deleted outright (#2312) — Вигляд lives only in the header now (decision #2132), there is no settings-ring category for it to redirect into.
- **Practice/Content Hub are link-outs, not drum cells** — despite being listed in `_categories` and rendered as ring tabs, selecting them doesn't show inline content like the other four categories; they immediately navigate away. This is a real inconsistency in what "a category in this drum" means (four render inline, two redirect) that #1890's unification work should resolve one way or the other. **Content Hub is removed entirely** per the ratified design (#2132) — moot once live-migrated.
- **Live page not yet migrated to the ratified ring/no-dock design** (#2132) — depends on the shared ring/master-detail components from #2130/#2131's implementation, tracked as a follow-up.
- **«Сповіщення»/«Приватність» have no backing domain/application code** — this pass stubs them on the ring (placeholder body); real field design and the underlying commands/queries are out of scope here, per explicit user direction. Tracked as #2143 (Сповіщення) and #2144 (Приватність).
