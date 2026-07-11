# Gamification (`/admin/gamification`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/gamification` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Gamification/GamificationPage.razor` |
| **Layout** | AdminDisciplineGateLayout (nests `MainLayout` — see `../notifications/spec.md` Discrepancies) |
| **Auth** | gate / auth (tenant-resolved; no explicit role restriction in code, unlike `/admin/notifications`) |
| **Archetype** | Admin — see [`../../../archetypes.md`](../../../archetypes.md) |
| **Mockup** | `./mockup.html` |
| **Эталон** | N/A |
| **Status** | washi-done — this pass, **⚠️ open canon question, see Discrepancies — not resolved here** |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## ⚠️ Open question (do not resolve here)

Per `docs/ui/sitemap.md`'s own flag on this route ("verify vs deprecated Щаблі/numeric-leaderboard decisions"), the team has an unresolved question about whether the achievement-unlock model this page renders (binary `Unlocked`/`UnlockedAt` per achievement `Type`, no numeric score) is the **current** gamification model or a **superseded** one (the "Щаблі" milestone concept referenced in FlowOS's trust-economy domain memory carries the same `domain:trust` — `TrustLedger`/`Щаблі` — namespace, and it isn't clear from this page alone whether they're the same concept, a predecessor, or unrelated). This spec describes **what the code renders today** and does **not** guess which model is authoritative — that's a domain/product decision, not a UI-spec one.

## Purpose

Per-client achievement lookup for studio staff: pick a client, see their unlocked/locked achievements in a paginated grid.

## Component inventory

`FlowAppView` (Master-only — no `Detail` slot used) · `FlowClientPicker` · `FlowDataGrid<AchievementDto>` (columns: type, unlocked yes/no, unlocked-at) · `FlowButton` ×2 (prev/next pagination, secondary style).

## Behaviour

Selecting a client loads page 1 of their achievements (`GetClientAchievementsAsync`, page size 20); prev/next reload the corresponding page. Clearing the client selection clears the grid and resets `_searched` (distinguishing "never searched" from "searched, zero results" for the empty-state).

## Required states (page-canon §8)

| State | Trigger | Behaviour in code |
|---|---|---|
| forbidden | Tenant claim doesn't resolve | Nested inside its own `flow-admin-page`/`flow-state-panel[role=alert]` wrapper — the only route in this batch that re-wraps the shell instead of reusing the outer `FlowAppView`. |
| initial / no selection | No client picked yet | Just the picker; grid area doesn't render at all (not an explicit empty-state, just absent). |
| loading | `LoadPageAsync` in flight | No visible loading indicator — `_isLoading` only disables the pager buttons; the grid keeps showing the previous page's rows until the new ones arrive. |
| ready | Client selected, `_achievements.Count > 0` | Grid + pager (pager only if `_totalPages > 1`). |
| empty | Client selected, searched, zero achievements | `FlowDataGrid`'s own `EmptyText`. |
| error | `GetClientAchievementsAsync` throws | Domain errors localized via `DomainErrorLocalizer`; unexpected errors fall back to a generic message — both rendered as the same inline error paragraph, no distinct treatment. |

## Discrepancies / backlog

- **No visible loading state** — `_isLoading` exists but only gates the pager buttons; there's no skeleton or spinner while a page loads, so a slow paginated fetch shows stale rows with disabled-looking buttons rather than any loading affordance.
- Same archetype-vs-code shell drift as the rest of this facet (`archetypes.md`'s sidebar/rail Admin archetype vs the actual `MainLayout`-nested shell) — not repeated per-file beyond this note; see `../notifications/spec.md`.
- See the ⚠️ open question above — resolving it may reshape this page (numeric vs binary, leaderboard vs milestone) more than a typical spec pass would.
