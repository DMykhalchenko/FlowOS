# Account settings (`/account/settings`) — page spec

> **D33 (DEC-295, owner 2026-10-13):** the security category lists the ways to sign in (any but the last can be removed) and «Вийти на всіх інших пристроях»; the list «Де ви ввійшли» is deferred.

| field | value |
|---|---|
| **Route** | none — conceptual path only, see Purpose; the one literal route under this path is `/account/settings/security` (a deep-link fallback) |
| **Page file** | none — there is no `@page "/account/settings"` in the codebase |
| **Layout** | N/A |
| **Auth** | auth |
| **Archetype** | Settings (component-canon §6a ring + line-rows, page-canon §5a) |
| **Mockup** | none of its own — the visual is pinned by page-canon §5a (the ratified #2132 Account screen) and by each role page's own `mockup.html` |
| **Эталон** | TRC-SHELL-001 (component-canon settings drum / `FlowRing` settings variant) |
| **Status** | live — documents the shipped, ratified design; written from the design source (#2132 + its amendments), not reverse-engineered from `SettingsPage.razor` |

## Purpose

**There is no single `/account/settings` page.** Per `../../me/settings/spec.md`'s ratified IA note (2026-07-02, still true): `/me/settings`, `/practitioner/settings`, and `/admin/settings` are each independent standalone pages with their own `@page` route — not cells of one shared route. Full cross-facet route unification is tracked separately as **#1890** and has not happened.

What IS shared across all three is the **`SettingsShell`** component (`../../components/SettingsShell/spec.md`) — the ring + master-detail surface that implements page-canon §5a's ratified "Account screen." Each role page supplies its own category list and body components to the same shell, so the *surface* is one design even though the *route* is three pages. `docs/ui/pages/account/settings/` is this folder's home for that shared surface's documentation — not a fourth page.

The one literal route under this path, `/account/settings/security`, is a pure **deep-link fallback** (`./security/spec.md`) — it exists only so external/legacy links (bookmarks, and the server-side Google/Facebook link-unlink redirects in `AccountEndpoints.cs`) keep working, and immediately client-side-navigates to `/me/settings?active=security`. `/account/settings/appearance` is retired with no fallback (Вигляд's route isn't coming back, only the ring category is — see `../../me/settings/spec.md` Discrepancies).

Reached via the top-bar account menu's **Налаштування** item (page-canon §1/§5a), which routes each authenticated person to their own facet's settings page.

## Per-role category sets

Ratified 2026-07-07 (#2132), corrected/amended since as noted. Order is the ring order. **Taken from the design source (#2132 and its amending issues), not reverse-engineered from the `.razor` files** — the per-role pages below are each independently specced in full; this table is a cross-role index, not a duplicate of their content.

| Category | Учень (`/me/settings`) | Практик (`/practitioner/settings`) | Хост (`/admin/settings`) |
|---|---|---|---|
| Безпека | ✓ | ✓ | ✓ |
| Роль і студії | ✓ (unconditional, #2377) | ✓ | ✓ |
| Студія | — | — | ✓ |
| Простори | — | — | ✓ (#2564 — link-out to `/practitioner/venues`, not inline rows) |
| Інструктори | — | — | ✓ (#4764 — link-out to `/practitioner/instructors`, not inline rows) |
| Дисципліни | ✓ | ✓ | ✓ |
| Практика | — | ✓ | — |
| Довіра | — | ✓ (#2323) | — |
| Telegram | — | — | ✓ |
| Оплата (client-received payments) | ✓ (#2364, unconditional #2571) | — | — |
| Платіжна система (studio acquiring) | — | ✓ (only when independent, #2184) | ✓ |
| Підписка (platform billing) | — | ✓ **stub** (only when independent, #2184) | ✓ **stub** |
| Сповіщення | ✓ (#2143) | ✓ (#2143) | ✓ (#2143) |
| Вигляд | ✓ (restored #2609) | ✓ (#2609) | ✓ (#2609) |
| Приватність | ✓ (#2144) | ✓ (#2144) | ✓ (#2144) |

**Платіжна система** (receiving client payments — acquiring/payouts) and **Підписка** (platform billing, the studio's own FlowOS subscription) are two separate categories per AGENTS.md's platform-billing/client-payments separation rule — never merged.

## Gate rules

- **Учень hard onboarding gate** (page-canon §5, `/me/settings` only): a fresh Student lands with only Дисципліни unlocked until disciplines are saved; every other category renders inert (shown, not hidden) until then.
- **Практик / Хост Платіжна система + Підписка**: gated on `ICollaborationClient.IsIndependentAsync` resolving `true` (#2184) — not shown to a practitioner collaborating under a studio, since platform billing and acquiring are the studio's concern in that case.
- **Учень Оплата**: unconditional as of #2571 (previously gated on already holding a saved card — a category whose door was inside the room it gated).
- No other category is conditionally hidden; a `Locked` category (the hard-gate case) is shown inert, never removed from the ring.

## Stubbed categories — honest status

- **Підписка (Практик, Хост)** — `SettingsStubBody` with an overridden message, by decision (#2142, 2026-07-10): `docs/product/licensing-and-monetization.md` has no concrete pricing/billing-cycle/processor decision yet, so there are no real fields to build. Not a placeholder-for-placeholder's-sake — the copy explicitly says why ("Paid plans haven't launched yet — studio features are free for now").

Every other category listed above renders its real body component — see each role page's own spec for exact component names and shipped-vs-pending state within a category (e.g. `/me/settings`'s Оплата panel has its list+revoke half shipped, #2364, with add-a-card still pending under #2307).

## Required states (page-canon §8)

N/A at this index level — each role page and each category body owns its own states; see the per-role specs (`../../me/settings/spec.md`, `../../practitioner/settings/spec.md`, `../../admin/settings/spec.md`) and `../../components/SettingsShell/spec.md`.

## Discrepancies / backlog

- **No unified route** — `/account/settings` is not itself a page; see Purpose. Tracked for eventual unification under #1890, not scoped here.
- This spec is the missing page-level doc `SettingsShell/spec.md` and #2442 both flagged (`../../components/SettingsShell/spec.md` Discrepancies, resolved by this file's existence).
