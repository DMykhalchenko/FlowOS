# New-account profile gate (`/me/settings/profile`) — page spec

| field | value |
|---|---|
| **Route** | `/me/settings/profile` (gate mode under `?gate=new-account`) |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Student/NewAccountProfilePage.razor` |
| **Layout** | **MainLayout** — explicit `@layout MainLayout`, matching the sibling gate at [`../disciplines`](../disciplines/spec.md) and page-canon §8's settings-layout matrix. |
| **Auth** | auth (`[Authorize]`) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — flat form on the page tone (§0 lines-not-boxes), one key in the shell dock. |
| **Board** | `canvas/SignUpName.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 (onboarding gate, page-canon §5) — the same hard-gate pattern the disciplines gate uses. |
| **Status** | live — #5236 / DEC-121 (its SMS-only ruling 2 is DEC-122's) |

## Purpose

**The gate collects what the door stopped asking for.** Since DEC-121 the auth surface is one field —
a phone number — so an account created there arrives here with a verified number and nothing else: no
name, no email, no password. This screen asks for the two things worth asking once, in that order:

- **Name — required.** Until it is given, the account's display name is its own phone number (the
  placeholder `HandlePhoneDoorConfirm` sets), and every surface that renders a person renders a
  machine-readable key instead. That is the defect #5205 fixed for the email address, and the reason
  this field is the one thing the gate will not let past.
- **Email for recovery — optional.** A reserve authenticator (DEC-116 (ruling 3 is DEC-117's)) is worth offering at the one
  moment it is cheap to give and never worth blocking on. Giving it sends a confirmation letter
  immediately: an address nobody ever sends a token to can never be confirmed, and an *unconfirmed*
  address signs nobody in (`HandleLogin`, and #5191's external-login refusal) — so an address collected
  without that letter would be recovery that does not work.

Then [`../disciplines`](../disciplines/spec.md), as before. Reached WITHOUT `?gate=new-account` — from
settings later — this is an ordinary page and holds nobody.

## Component inventory

Canon vocabulary used: **`FlowLineField`** (name, email) · the **shell dock** (`ShellDockState` /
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
  (`AccountEndpoints.RenameFacetsAsync`), optionally sets the email and sends its confirmation letter,
  and redirects to `/me/settings/disciplines`.
- **Errors** are query-driven (`?error=<code>`) and rendered through this page's own switch with **no
  echo arm** — the rule #5201 established for the sign-in banner: this surface renders only strings the
  product authored. Codes: `display_name_required`, `display_name_too_long`,
  `display_name_looks_like_email`, `email_taken`, `email_invalid`, `no_profile`.
- **`display_name_looks_like_email`** (#5737) — the submitted name is refused before either facet is
  renamed when it is shaped like an email address (`local@domain.tld`). DisplayName is PUBLIC once a
  practitioner facet exists (the `/practitioners` directory row, the `/p/{slug}` hero), so an address
  must never reach it; refusing here, before the rename, keeps the two facets from disagreeing the way
  a refusal from `PractitionerProfile`'s own guard (after the student facet already renamed) would.
- **The email is refused BEFORE the rename**, so a half-applied gate cannot rename the person and then
  reject their address, sending them back to a form that no longer says why.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| **Ready** | Both fields empty, name autofocused, one dock key («Далі»). |
| **Error** | Inline `role="alert"` block above the fields; the typed values stay in the DOM (native form, no re-render). |
| **Loading** | None — the page holds no data of its own. |
| **Empty** | Not applicable. |
| **Offline / failed submit** | A native POST: the browser's own failure surface. |

## Discrepancies

- The email is set **without** confirmation gating, deliberately (see *Purpose*): an unconfirmed address
  is a claim about where a letter should go, not a credential, and nothing in the product treats it as
  one. The confirmation letter goes out from here; re-sending it is the existing
  `/account/resend-confirmation` path from settings.
