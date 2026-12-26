# PasskeyPrompt — spec

| field | value |
|---|---|
| **Type** | `PasskeyPrompt` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/PasskeyPrompt.razor` (interactive server component) + `src/Web/FlowOS.Web/Account/PasskeyPromptClient.cs` (`IPasskeyPromptClient` — gating query + dismiss verb) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §15 — Passkey offer (system surface) |
| **Vocabulary** | *(system surface — not Feed / Form / Settings; same kind as `CookieConsent` §12 / `InstallPrompt` §13)* |
| **Board** | `canvas/PasskeyOffer.html`, `canvas/PasskeyAdded.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |
| **Task** | #5619, parent epic #5590; findability emphasis #5992 |

## What it is

The offer to set up a passkey, shown to a signed-in account that has none (D52-A1). On a phone it is **a screen of its own** («Наступного разу —
без коду»); from 768 px, where no board draws it, it is a quiet corner card. It is a system surface like `CookieConsent` (§12) and
`InstallPrompt` (§13): not a Feed, not a Form, not a §4 modal.

**Not a registration step** (owner, 2026-09-14, #5619): the ceremony can fail, and registration is the worst moment to risk the sign-up. «Пізніше»
always closes it.

## Where it shows — and why here, unlike `InstallPrompt`

Mounted **only** in `FeedPage.razor` (`/me/feed`) — every sign-in door redirects here
(`AccountEndpoints.AuthenticatedHome`; a brand-new Telegram registration goes straight on to its first screen
since DEC-159 retired `/account/secure-your-account`). This is a narrower mount than `InstallPrompt`'s (which sits in `MainLayout` and is eligible
on every authenticated route): the owner ruling is specifically about the *first screen after sign-in*,
not general in-app engagement, so there is no reason to re-evaluate it on every navigation the way
`InstallPrompt` does.

## When it shows — the gate (`IPasskeyPromptClient.ShouldOfferAsync`)

Both of the following, both server-side, both re-checked on **every** mount (this page is the one the
account returns to after every sign-in, so "checked once" would mean "checked never again") — **plus
one client-side gate, added after live verification caught the collision it prevents (see below)**:

1. **The account has zero registered passkeys** — `UserManager.GetPasskeysAsync(user).Count == 0`. A
   `NotSupportedException` (passkey support not configured on this deployment) is read as "nothing to
   offer", matching `SecuritySettingsBody`'s own `_passkeysSupported` guard — the only other caller of
   this API.
2. **No active «Пізніше»** — `user.PasskeyOfferDismissedUntil is null OR that instant has already
   passed`.

**There is no separate "signed in with a weaker key" check, and that is not an omission.** The owner's
ruling reads *«показувати знову при наступному вході більш слабким ключем»* (show again at the next
sign-in, with a weaker key) — but an account gated on condition 1 has, by construction, no passkey to
sign in *with*. Every sign-in such an account can make is necessarily through something weaker
(password, Telegram, Google/Meta). The ruling describes the ordinary circumstance of the next sign-in,
not a third condition to track — adding an `AuthenticationMethod` claim across every sign-in door
(password, passkey, Telegram, Google, Meta) for a check that condition 1 already implies would be
inventing a mechanism the ruling does not actually call for.

Shown to Telegram- and social-signed-in accounts too, per the same ruling — condition 1 alone already
covers this; there is no separate carve-out or exclusion for how the account was created.

**Third gate, client-side: `CookieConsent` must have reached a decided state.** Both are bottom-anchored
banners occupying the identical rectangle (`left/right/bottom` are byte-for-byte the same CSS, per
component-canon §0's "one visual family" rule for this surface kind), and `CookieConsent`'s own z-index
(40) sits above this component's (38, §15) — so on the single most common path this feature exists for
(a brand-new account's very first screen, where consent is *by definition* still undecided) the offer
rendered **and was immediately buried, unreadable, behind the consent notice**. This was not reasoned
through at design time — the spec originally argued only about `InstallPrompt`'s timing (their
navigation-count gate keeps them from coinciding) and never considered `CookieConsent` at all — and it
shipped exactly that way once. Caught live (`docs/ui/components/verify` skill, #5619 self-review,
2026-09-14): a DOM probe showed `section.pp` present and correctly gated the very first time, but the
screenshot showed only the consent banner — the gap between "the key exists" and "it works" the DoD's
own rule names. Fixed the same way `InstallPrompt` already had to solve it: `wwwroot/js/passkey-prompt.js`
exposes `flowosPasskeyPrompt.isConsentDecided()` (reads `window.flowosConsent.get().decided`) and
`onConsentChanged(dotNetRef)` (subscribes to the `flowos:consent-changed` event `consent.js` dispatches on
decision); the component checks the former on first render and, if not yet decided, registers the latter
and reveals itself once the callback fires. The server-side gate (zero passkeys, no active dismissal) is
still resolved first and does not depend on consent — only the *reveal* waits.

## Dismissal — on the account, 30 days

**«Пізніше»** calls `IPasskeyPromptClient.DismissAsync(userId)`, which sets `FlowOSUser.PasskeyOfferDismissedUntil` to now + 30 days (D52-A1; it
was 7 days until #13551). The state lives on the account, not in `localStorage`, so it holds on every device (owner, 2026-09-14).

## The device must be able to hold a passkey

The offer is revealed only when `isUserVerifyingPlatformAuthenticatorAvailable()` answers yes (D52-A1: not without a built-in authenticator),
read by `wwwroot/js/passkey-prompt.js`.

## Accepting the offer — the same ceremony, started by the tap

**«Додати ключ доступу»** carries `data-passkey="register"`: `passkey.js` runs the one registration ceremony the product has (the same one as
«Безпека»), inside the tap itself. `data-passkey-stay` makes it raise `flowos:passkey-added` instead of reloading, and the surface then says
«Готово. Ключ доступу додано» with one key, «Продовжити». A cancelled or refused ceremony leaves the offer as it was.

## Behaviour

| Trigger | Effect |
|---|---|
| Mount, gate passes, device can, consent decided | The offer renders |
| Any gate fails | Nothing renders |
| «Додати ключ доступу», ceremony succeeds | «Готово» state |
| «Продовжити» | The offer closes; the feed is under it |
| «Пізніше» | `DismissAsync`, the offer closes |

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | The server-side gate is awaited in `OnInitializedAsync`; if it passes, the banner still withholds itself until the client-side consent-decided check resolves (`OnAfterRenderAsync`) — no skeleton for either wait (a system-surface banner popping in a beat after the feed's own content is the same entrance `InstallPrompt`/`CookieConsent` already use, and a skeleton for a single-line banner would be more layout noise than the thing it guards). |
| mutation pending (dismiss) | The ghost key disables itself for the round trip's duration — sub-second (one indexed `FindByIdAsync` + one `UpdateAsync`), so no separate spinner state; matches the retired `secure-your-account`'s own documented absence of a mutation-pending state on comparably small posts. |
| mutation success (dismiss) | Banner disappears. |
| mutation failure (dismiss) | Not surfaced distinctly — the banner simply stays, and the next mount re-evaluates the gate. A failed dismiss here carries none of the risk a failed payment or booking write would; re-showing the same closeable offer is a fully acceptable failure mode. |

## Placement

- **Phone:** fixed, the whole screen (`z-index: 38`): above the dock, below `InstallPrompt` (39) and `CookieConsent` (40). Wordmark top right, the
  mark in a circle, the title, one sentence, the two keys at the bottom.
- **From 768 px:** the corner card near the header (#4972), without the wordmark and the mark.

## API (the `.razor` half)

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| *(none)* | | | Reads the signed-in user id from the cascading `AuthenticationStateTask`, same pattern `MainLayout`/`FeedPage` already use (`TryGetUserId`, `ClaimTypes.NameIdentifier`). |

Injected: `IPasskeyPromptClient`, `IStringLocalizer<PublicResource>`, `IJSRuntime`.

## Accessibility

`role="dialog"` with `aria-modal`, named by its title; both keys are `<button>`s of at least 48px; AA contrast in both themes. The mark is
decorative (`aria-hidden`).

## Out of scope

- The WebAuthn creation ceremony itself — owned entirely by `SecuritySettingsBody`/`PasskeyEndpoints`,
  unmodified by this task.
- The retired `secure-your-account` page (DEC-159; its spec is deleted) — its own DEC-120 scope was
  the post-registration reserve-authenticator offer for Telegram-only accounts specifically, a
  different surface with a different trigger (`TelegramSignInRegistration`'s
  `IsNewAccountRegistration` flag) and a different (client-count-of-one, shown-once) shape. This
  component is the "UI question for its own issue with its own canon" that spec's Purpose section
  named and deliberately left open.
