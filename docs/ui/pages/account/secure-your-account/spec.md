# Secure your account (`/account/secure-your-account`) — page spec

| field | value |
|---|---|
| **Route** | `/account/secure-your-account` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/SecureYourAccountPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | authenticated (default `[Authorize]` from `Components/Pages/_Imports.razor`; no `[AllowAnonymous]`) |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | washi-done (#5138) |


> **DEC-158 (ratified 2026-10-02, #6913) — auth confirm keys are in the flow.** The page asks for the new password **once** (no «Confirm password»; the eye toggle shows what was typed — `/account/change-password` skips the comparison when no confirmation is posted, Settings → Security still sends one). The page's primary key — «Продовжити / skip» — is an `AuthSubmit` link in the flow, not a dock key. Layout contract: [`../sign-in/spec.md`](../sign-in/spec.md) → *Layout*. Prose below that describes `AuthDock` keys for this page is the pre-DEC-158 shape.

## Purpose

FlowOS#5138. DEC-116 made the phone number the account's identifier, confirmed only by a Telegram
binding — so an account registered through the Telegram sign-in door (#5136) has, at the moment it is
created, exactly one way to prove itself. Losing that Telegram account loses the FlowOS account with
it: DEC-101's revoke-on-rebind is what changes *which* Telegram account confirms a number, and it has
nothing to rebind to if there was never a second door.

Owner ruling (2026-09-05, on this issue): the account is offered a second door **right after
registration**, not required to add one. The risk is stated out loud rather than left to a footnote —
the same "a hard surface owes the person an explanation" instinct as [`page-canon.md`](../../../page-canon.md)
§5's hard-gate rule, deliberately **not** reusing that mechanism: this screen is skippable by design,
never re-asserts on navigation, and holds nothing.

**Owner ruling (2026-09-06, DEC-120) — what this screen is now FOR.** DEC-116 left one question open in
its own words ("whether and when a Telegram-only account is offered or required to add one is genuinely
undecided"), and #5138 — this screen — did not answer it: it shipped the proactive offer and closed,
leaving "what happens when access is ALREADY lost" without an owner (#5225). DEC-120 answers it:
**recovery for a Telegram-only account is an SMS one-time code to the account's own number**, using the
reserve channel DEC-117 already ratified and #5147 already shipped. A reserve authenticator stays
**optional** — the product may *remind* that adding one is what recovery depends on, and may not require
one.

So this screen keeps its shape exactly (skippable, shown once, holds nothing) and changes meaning: it is
no longer the *only* way back into a Telegram-only account. It covers the residual case SMS cannot — a
person who lost the **number itself** (SIM gone, number recycled, travelling without it), for whom the
optional reserve is still the only door. That is a real gap rather than a growth nag, which is why
DEC-120 permits a reminder at all. **Where and how often such a reminder appears is deliberately not
ruled and is not invented here** — it is a UI question for its own issue with its own canon, and
`page-canon.md` §5's hard-gate mechanism remains explicitly not the pattern.

**The invariant this whole task exists for:** none of the three actions on this page can ever become a
way to change the phone number. Google, Meta and a password are reserve **authenticators** — they let a
person back into an *existing* account — never a second path to the account's *key*. See Behaviour.

## Reached from

Exactly one place: `TelegramSignInEndpoints.CompleteAsync`, and only on the branch where the code being
consumed carries `TelegramSignInCode.IsNewAccountRegistration == true` (set by
`TelegramSignInRegistration.TryCompleteAsync`, the only call site that both creates an account and
resolves a sign-in code). An ordinary returning sign-in through the same door resolves a code that
never carries the flag and goes straight home — «Актуальне», `/me/feed` (#6368; `/me/workspace` under #6318). Not navigated to directly, and not
shown again on a later sign-in — the ruling's "right after registration" is anchored to the one event
that is actually a registration, not to "does this account still have no backup" (which would nag a
returning user who deliberately skipped it every time they open the app).

## Component inventory

**`FlowLineField`** (`Type="password"`, matching `SecuritySettingsBody`'s own password rows exactly —
`Name="NewPassword"` / `Name="ConfirmPassword"`) + plain `flow-button-secondary` buttons for the two
provider rows + **`AuthDock`** (skip only — no back key, there is nowhere to go back to) +
[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md) (`.auth-util`), in the funnel's canon
order **content → `.auth-util` → `AuthDock`**. No icons on the provider buttons — `SecuritySettingsBody`'s
own equivalent rows (`sec-edit` links) carry none either; inventing one here would be a second visual
language for the same action.

## Behaviour

Three actions, each posting to an **existing, unmodified** endpoint — this page adds no new mechanism:

- **Password** — `POST /account/change-password`, the same `AddPasswordAsync` branch
  `SecuritySettingsBody`'s password form already uses for an account with none. No `CurrentPassword`
  field (there is nothing to type into it — the same reasoning `HandleChangePassword`'s own comment
  gives).
- **Google / Meta** — `POST /account/link-google` / `POST /account/link-facebook`, the same
  authenticated `AddLoginAsync` challenge `SecuritySettingsBody`'s link rows use. Rendered only when
  `IAuthenticationSchemeProvider` reports the scheme configured (`_googleConfigured`/
  `_facebookConfigured` — the same #3842 check, copied rather than shared because it is two lines and
  the alternative is extracting a helper for one caller each).
- **Skip** — a plain link home, `/me/feed` («Актуальне», #6368; was `/me/workspace` under #6318). No POST, no state written, nothing to undo.
  - **Unless the door carried a registration intent (#6673).** Then the skip link is where that intent routes a new account: `/activate` for `teach`, `/onboarding/host` for `host`. `learn` and no intent keep `/me/feed`. The endpoint spends the intent cookie and passes the parsed value as `?intent=`, which this page maps through the same allow-list and never echoes. See [`../sign-in/spec.md`](../sign-in/spec.md) → *Registration intent*.

**Why none of the three can change the number.** `HandleChangePassword` and the link endpoints touch
`UserManager` password/login state only; nothing on this page, or on the endpoints it posts to, ever
calls `SetUserNameAsync` or assigns `FlowOSUser.UserName`. The only two places that ever do are
`FlowOSUser.CreatePlatformUser`/`CreateTenantUser` (account creation) and one rollback line in
`HandleChangeEmail` restoring a failed update — enforced by
[`AccountKeyImmutableOutsideCreationGuardTests`](../../../../../tests/Architecture/FlowOS.Tests.Architecture/Platform/AccountKeyImmutableOutsideCreationGuardTests.cs).
A number change (DEC-116's "prove the new number via Telegram, DEC-101 revokes the old binding") is not
built anywhere yet — not on this page, not on Security settings, not through any reserve authenticator
— so the invariant currently holds by absence of the capability, not by a check this page adds. The
guard test exists so that whichever future issue *does* build that path is forced to reason about this
one explicitly, rather than discovering it by breaking the guard.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | N/A — static content, one scheme-availability check server-side before first render. |
| mutation pending | Not implemented — same as every sibling in this funnel (see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies). |
| mutation success / failure | Not observed on this page — see Discrepancies. |

## Discrepancies / backlog

- **Success/failure of all three actions is invisible here.** `HandleChangePassword` redirects to
  `/me/settings?active=security`; the link callbacks redirect to `/account/settings/security`. Both are
  shared, heavily-used Security-settings endpoints and this page deliberately does not touch their
  redirect targets — doing so for one caller would mean threading a `ReturnUrl` through code that today
  has none, for endpoints every other user of Security settings also depends on. The practical effect:
  a fresh account (disciplines not yet chosen) that sets a password or links a provider from THIS page
  lands on a Settings screen still held by the disciplines hard gate (page-canon §5) rather than seeing
  a confirmation banner — the write succeeded, but the person sees the discipline picker next, not
  "password set." Named rather than fixed here; a `ReturnUrl` on those endpoints is its own change with
  its own risk to the primary Security-settings flow.
- No mutation-pending state on the password form or the two provider buttons, matching every other page
  in this funnel.
