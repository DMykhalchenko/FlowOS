# New-account profile gate (`/me/settings/profile`) — page spec

| field | value |
|---|---|
| **Route** | `/me/settings/profile` (gate mode under `?gate=new-account`) |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Shared/Settings/NewAccountGateBody.razor` (hosted by `/settings?active=profile&gate=new-account`) |
| **Layout** | **MainLayout** — explicit `@layout MainLayout`, matching the sibling gate at [`../disciplines`](../disciplines/spec.md) and page-canon §8's settings-layout matrix. |
| **Auth** | auth (`[Authorize]`) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — flat form on the page tone (§0 lines-not-boxes), one key in the shell dock. |
| **Board** | `canvas/SignUpName.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 (onboarding gate, page-canon §5) — the same hard-gate pattern the disciplines gate uses. |
| **Status** | live — #5236 / DEC-121 (its SMS-only ruling 2 is DEC-122's) |

## Purpose

**The name step of a new account** (board `SignUpName`, D32-A6). Since DEC-121 the auth surface is one field — a phone number — so an account
created there arrives here with a proved number and no name. The screen shows:

- **«Імʼя» — required, «Прізвище · необовʼязково».** Until a name is given, the account's display name is its own phone number (the placeholder
  `HandlePhoneDoorConfirm` sets), and every surface that renders a person renders a machine-readable key — the defect #5205 fixed for the email
  address. The two are joined into one display name.
- **The proved number**, masked, with «підтверджено ✓». No line when the account has no confirmed phone.
- **The consent line** — continuing accepts the terms (`/terms`) and the privacy policy (`/privacy`), and says what a teacher will see (DEC-391).
- **No e-mail** (#13550). A recovery address is added from «Безпека».

Then [`../disciplines`](../disciplines/spec.md), as before. Reached WITHOUT `?gate=new-account` — from
settings later — this is an ordinary page and holds nobody.

## Component inventory

Canon vocabulary used: **`FlowLineField`** (first name, surname) · the **shell dock** (`ShellDockState` /
`FlowDock`), the same dock the disciplines gate enters. Nothing here draws a dock of its own.

**Why the key is in the shell dock and not on the page.** The first implementation drew its own fixed
dock and it landed on the nav dock's own pixels — two docks, one position, the confirm key underneath.
`ShellDockState.Enter` is the mechanism that already exists for exactly this, and the disciplines gate
is its precedent.

**How the dock key submits a form it does not know about.** The dock renders its own `<button>` outside
this page's `<form>`, so the key calls `window.flowosSubmitForm('np')` — `requestSubmit()`, not
`submit()`, so the browser still runs constraint validation and a missing name is still refused by the
browser before the POST. A named window function rather than an inline eval string, per CSP
`script-src 'self'` (#602).

## Behaviour

- **The gate holds** (`ShellGateState.SetHardGate(true, "profile")`), so `FlowDock` locks and there is
  no way out. Without it a person taps «Стрічка» and walks out of the gate still named after their own
  phone number — and MainLayout's own key gate (#5137) cannot catch that, because the number IS
  confirmed for exactly this account.
- **The dock offers no Close.** A gate with an exit is not a gate; the disciplines gate makes the same
  choice through `CloseEnabled: !HardGate`.
- **Submit** posts `/account/complete-profile`, which renames both facets
  (`AccountEndpoints.RenameFacetsAsync`)
  and redirects to `/me/settings/disciplines`.
- **Errors** are query-driven (`?error=<code>`) and rendered through this page's own switch with **no
  echo arm** — the rule #5201 established for the sign-in banner: this surface renders only strings the
  product authored. Codes: `display_name_required`, `display_name_too_long`,
  `display_name_looks_like_email`, `no_profile`.
- **`display_name_looks_like_email`** (#5737) — the submitted name is refused before either facet is
  renamed when it is shaped like an email address (`local@domain.tld`). DisplayName is PUBLIC once a
  practitioner facet exists (the `/practitioners` directory row, the `/p/{slug}` hero), so an address
  must never reach it; refusing here, before the rename, keeps the two facets from disagreeing the way
  a refusal from `PractitionerProfile`'s own guard (after the student facet already renamed) would.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| **Ready** | Both fields empty, first name autofocused, one dock key («Далі»). |
| **Error** | Inline `role="alert"` block above the fields; the typed values stay in the DOM (native form, no re-render). |
| **Loading** | None — the page holds no data of its own. |
| **Empty** | Not applicable. |
| **Offline / failed submit** | A native POST: the browser's own failure surface. |

## Discrepancies

- The board draws the step on its own, with the wordmark and the language switch; the app hosts it as the gate of `/settings` (#6951), so the
  shell is around it and the «Далі» key sits in the dock.
- D32-A6 also says the accepted document versions are recorded; phone registration records none yet.
