# Practitioner settings (`/practitioner/settings`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/settings` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/SettingsPage.razor` |
| **Layout** | `MainLayout` (explicit override) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the canon **editing surface** (component-canon §4a). |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-IA-NAV-001, page-canon §5a |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The practitioner's Account/settings surface reached via the top-bar gear. Per the same ratified IA note as `/me/settings` (2026-07-02, #1890 tracked): `/practitioner/settings/*` is its own independent standalone page, not a shared cross-facet shell.

It also implements the **hard onboarding gate** (page-canon §5): a fresh Practitioner lands here with only «Дисципліни» unlocked until disciplines + activation are saved.

**Ratified design (smith, 2026-07-07, #2132) — supersedes the flat-drum + Save/Guide/Close-dock direction below.** The group selector is a **ring** (component-canon §6a's law), not a flat tab strip. Active group's content is **line-rows**, no full-width buttons, **no Save/Guide/Close dock**. Target tab set: **Безпека · Роль і студії · Дисципліни · Практика · Платіжна система** *(independent practitioner only)* **· Підписка** *(independent practitioner only)* **· Сповіщення · Приватність**. Wide (≥880px): master-detail (`FlowMasterDetail`, component-canon §6b). «Платіжна система» (#2141), «Підписка» (#2142), «Сповіщення» (#2143), «Приватність» (#2144) are new sections stubbed here — full field design deferred to those follow-ups.

**Implementation-pending**: the live page still renders the old flat `SettingsDrum` + contextual Save/Guide/Close dock documented below — this pass updates canon (mockup + spec) without touching the live page yet; live migration depends on the shared ring/master-detail components from #2130/#2131's implementation.

## Component inventory (current — pending live migration)

`SettingsDrum` (the flat category strip) · `SecuritySettingsBody` · `DisciplineChips` · `PracticeSettingsBody` · the shell's contextual dock (`ShellDockState`) · a Guide strip. **Retired** per the ratified design above.

**Target inventory:** the feed ring component + `FlowMasterDetail` (both from #2130) hosting `SecuritySettingsBody` / `RolesSettingsBody` (currently missing — see Discrepancies) / `DisciplineChips` / `PracticeSettingsBody` (all unchanged) plus the four new stub sections, each saving inline (no shared dock).

## Behaviour

- Categories are built dynamically: **Security · Disciplines · Practice**. **Role & studios** appears in the ratified tab list but has no corresponding entry in the live `_categories` build today — see Discrepancies.
- **Hard gate**: if `ShellGate.HardGateActive` (no disciplines saved / profile not activated), the active category is forced to `disciplines`, other categories are locked, and the dock's Close key is disabled. This locked-siblings behaviour is **unchanged** by the ratified design.
- Selecting a category is blocked while the hard gate is active, except for `disciplines`.
- The dock (`Dock.Enter`) is re-armed on every category switch: `OnSave` only does real work for `disciplines` (`SubmitDisciplinesAsync` — sets disciplines, then activates the profile); other categories' save handler is a no-op. **Retired** per the ratified design — dock removed, each row saves inline.
- Saving disciplines calls `SetDisciplinesAsync` + `ActivateProfileAsync`, marks the onboarding gate cleared, and navigates to `/practitioner/profile`.
- Disposes cleanly: unsubscribes from `Dock.Changed` and calls `Dock.Exit()`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| hard gate (first-run, no disciplines/activation) | Every category but Disciplines locked (lock glyph, dock Close disabled). |
| initial loading (profile fetch) | `Onboarding.Loading` text while `_loading` (during `OnInitializedAsync`'s profile fetch), only inside the `disciplines` category body. |
| no profile found | Redirects to `/activate` — no in-page empty state. |
| validation failure (disciplines save) | `InvalidOperationException.Message` surfaced via `DisciplineChips`'s `Error` parameter. |
| mutation pending | `_saving` flag guards double-submit on the disciplines save path only. |
| other categories (security/practice) | No page-level loading/error/success state — delegated to their own body components. |

## Discrepancies / backlog

- **«Роль і студії» is in the ratified tab list but not in the live `_categories` build** (`security`/`disciplines`/`practice` only) — no `RolesSettingsBody` wiring exists here yet. Needs adding during live migration, not assumed to already exist.
- **Live page not yet migrated to the ratified ring/no-dock design** (#2132) — depends on the shared ring/master-detail components from #2130/#2131's implementation, tracked as a follow-up.
- **«Платіжна система»/«Підписка»/«Сповіщення»/«Приватність» have no backing domain/application code** — this pass stubs them on the ring; tracked as #2141/#2142/#2143/#2144 respectively.
- **Resolved (#2184):** «Платіжна система»/«Підписка» now appear in the ring only when `ICollaborationClient.IsIndependentAsync` resolves `true` (no `Active` `StudioCollaboration` for the actor) — `RefreshCategories()` conditionally adds both ids, defaulting to hidden while the read is in flight so a studio-employed practitioner never sees them flash. This spec's broader staleness (still-old `SettingsDrum` component inventory, missing «Роль і студії» discrepancy) predates this task and is out of scope here.
