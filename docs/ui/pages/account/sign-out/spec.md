# Sign out (`/account/sign-out`) — page spec

> **D32 (DEC-290, owner 2026-10-13):** sign-out has no page: it goes to the welcome screen with the plate «Ви вийшли».

| field | value |
|---|---|
| **Route** | `/account/sign-out` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/SignOutPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | auth |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

A confirmation interstitial before logging the user out — a destructive-ish action per component-canon §10 ("confirmation dialogs are allowed for destructive … actions"), rendered as a full page rather than a dialog.

## Component inventory

**`AuthDock`** (Cancel · Sign out, the danger key styled `adk-danger` rather than `adk-confirm`) · **[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`, locale + theme stacked as one unit), in the canon order **copy → `.auth-util` → `AuthDock`**. The theme half arrived with #3850, which moved the toggle out of `AccountLayout`'s card-top into this row on every auth page.

## Behaviour

- Static confirmation copy + a `POST /account/logout` form.
- **Cancel** navigates to `/admin/schedule` — not back to wherever the user came from (see Discrepancies).
- **Sign out** (danger-styled key) submits the logout POST.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| mutation pending | Not implemented — no disabled/loading state on the Sign-out key during the POST. |

No other required-states rows apply — this is a single static confirmation, no data fetch, no validation.

## Discrepancies / backlog

- **Cancel always routes to `/admin/schedule`**, regardless of which role/facet the signed-in user is actually in (a Student or Practitioner cancelling here lands on an Admin route they may not even have access to). This looks like a copy-paste default rather than a role-aware "back" destination — cross-reference with the `/error/404` and `/error/500` pages, which share the same `/admin/schedule` "go to dashboard" target (see [`../../error/404/spec.md`](../../error/404/spec.md)); likely worth a single follow-up fix covering all three.
- Danger-key styling (`adk-danger`) is not yet documented in component-canon's Buttons section (§3), which only defines primary/ghost — this page introduces a third visual variant that should be named and ratified in canon, not left implicit.
