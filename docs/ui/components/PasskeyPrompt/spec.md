# PasskeyPrompt — spec

| field | value |
|---|---|
| **Type** | `PasskeyPrompt` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/PasskeyPrompt.razor` (interactive server component) + `src/Web/FlowOS.Web/Account/PasskeyPromptClient.cs` (`IPasskeyPromptClient` — gating query + dismiss verb) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §15 — Passkey offer (system surface) |
| **Vocabulary** | *(system surface — not Feed / Form / Settings; same kind as `CookieConsent` §12 / `InstallPrompt` §13)* |
| **Board** | `canvas/Security.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |
| **Task** | #5619, parent epic #5590; findability emphasis #5992 |

## What it is

An **unobtrusive, dismissible, bottom-anchored banner** offering to set up a passkey, shown to any
signed-in account that still has none. It is a system surface, the same kind as `CookieConsent` (§12)
and `InstallPrompt` (§13): not a Feed, not a Form, not a §4 modal.

**Not a registration step.** Owner ruling, 2026-09-14 (quoted in full on #5619): the passkey ceremony
can fail on a device with no biometric hardware, and registration is the worst moment to risk sinking
the whole sign-up over it — the offer is a closeable invitation on the **first screen after sign-in**,
never a gate the account must clear.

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
2. **No active dismissal floor** — `user.PasskeyOfferDismissedUntil is null OR that instant has already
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

## Dismissal — server-side, unlike `InstallPrompt`

**«Не зараз»** calls `IPasskeyPromptClient.DismissAsync(userId)`, which sets
`FlowOSUser.PasskeyOfferDismissedUntil` to `now + 7 days` (`DismissPasskeyOffer`, Platform domain) and
persists it through `UserManager.UpdateAsync`. This is a deliberate divergence from `InstallPrompt`'s
`localStorage` dismissal: the owner ruling requires the floor survive a device change (*«Стан відмови
зберігається на акаунті»* — the dismissal state lives on the account), and reaching someone who signs in
from more than one device is the entire reason this feature exists. A client-side-only dismissal would
re-offer on every new device, which is not "at the next sign-in" — it is "immediately, elsewhere."

No JS for the STATE itself — unlike `InstallPrompt`/`CookieConsent`, which must work on anonymous,
potentially static-SSR public pages and so own a first-party JS file holding their actual dismissal/
consent state. This component only ever renders inside an authenticated `MainLayout`/`FeedPage` circuit,
so its dismiss/accept round trip is a normal server call (`IPasskeyPromptClient`), not a JS interop
bridge — the account IS the state. The one JS file it does carry
(`wwwroot/js/passkey-prompt.js`) is narrower: it does not hold any of this component's own state, it
only *reads* `CookieConsent`'s (see the consent-decided gate above) — the smallest surface that could
answer "has the other banner finished deciding" without this component reaching into `consent.js`'s
internals directly.

## Accepting the offer — routes to Security settings, does not duplicate the ceremony

**«Додати ключ доступу»** (primary key) navigates to `/me/settings?active=security` — the same
route+query `MainLayout`'s account-key gate already uses to land a person on the Security tab. It does
**not** launch the WebAuthn creation ceremony inline. `SecuritySettingsBody` already owns that ceremony
in full (`HandleCreationOptions`/`HandleRegister`, `PasskeyEndpoints.cs`) — building a second one here
would be exactly the "second visual language for the same action" the retired `secure-your-account` spec
(DEC-159) had declined for its own provider rows. One ceremony, one caller.

## Component inventory

Plain markup + two `flow-button`-family keys, same visual family as `InstallPrompt`'s `.ip-key`
pair (`§13`) — reused rather than restyled. No icon: `SecuritySettingsBody`'s own passkey/provider rows
carry none either (component-canon §13 precedent: inventing an icon here for a surface the rest of the
funnel renders bare would be its own second language).

## Behaviour

| Trigger | Effect |
|---|---|
| Mount, gate passes | Banner renders, entrance animation (shared `rise` treatment, §13) |
| Mount, gate fails | Banner renders nothing — not `hidden`, genuinely absent (no JS reveal step is needed here, unlike `InstallPrompt`, because the gate is resolved server-side before first paint) |
| **«Додати ключ доступу»** | `Nav.NavigateTo("/me/settings?active=security")` |
| **«Не зараз»** | `DismissAsync`, then the banner hides for this circuit (no full reload needed — a bool flip) |

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | The server-side gate is awaited in `OnInitializedAsync`; if it passes, the banner still withholds itself until the client-side consent-decided check resolves (`OnAfterRenderAsync`) — no skeleton for either wait (a system-surface banner popping in a beat after the feed's own content is the same entrance `InstallPrompt`/`CookieConsent` already use, and a skeleton for a single-line banner would be more layout noise than the thing it guards). |
| mutation pending (dismiss) | The ghost key disables itself for the round trip's duration — sub-second (one indexed `FindByIdAsync` + one `UpdateAsync`), so no separate spinner state; matches the retired `secure-your-account`'s own documented absence of a mutation-pending state on comparably small posts. |
| mutation success (dismiss) | Banner disappears. |
| mutation failure (dismiss) | Not surfaced distinctly — the banner simply stays, and the next mount re-evaluates the gate. A failed dismiss here carries none of the risk a failed payment or booking write would; re-showing the same closeable offer is a fully acceptable failure mode. |

## Placement — bottom-anchored, above the dock, never over it

Same law as §12/§13: the nav-dock is permanent and carries the primary action, so the transient banner
is the one that offsets — `--bottom-bar-h` — and sits below the dock in z-order. `z-index: 38`, one
below `InstallPrompt`'s `39`: the two are not expected to coincide in practice (`InstallPrompt` needs
**≥2 in-app navigations** before it is even eligible, while `PasskeyPrompt`'s entire premise is the
**first** screen after sign-in — the earliest possible moment), but ordered defensively regardless,
the same reasoning §13 gives for its own ordering under `CookieConsent`.

## Findability emphasis (#5992)

Owner feedback: the banner read as one more feed item and was hard to notice. Owner ruling
2026-09-24 (#5992): **emphasis only, no placement change** — the bottom-anchored/unobtrusive/
dismissible law from #5619 is unchanged; a real placement/prominence change was the alternative
considered and explicitly declined.

Two tone/line adjustments, both already-sanctioned techniques (component-canon §0), no new visual
language:

- **Background lifted from `--paper-1` to `--paper-2`** — the same "lifted by tone, never a border
  or shadow" treatment the calendar's "today" cell already uses (component-canon §6), one step
  further up the `--paper-deep → --paper → --paper-1 → --paper-2 → --sel/--take-lo` ladder than the
  ordinary `--paper-1` system-surface tone `CookieConsent`/`InstallPrompt` still use.
- **A faint `--take-glow` on the banner's own line** — permitted by §0 law 1 ("a line may carry
  minimal glow by depth (raised → faint glow on the line)"): this element is already raised (fixed,
  z-index 38 above feed content), so the glow marks depth already present rather than inventing a
  new state.
- **Copy promoted from `--sumi-2` (secondary) to `--sumi` (primary ink)** — the muted secondary tone
  read the same as the feed's own row metadata; full-contrast ink is the copy's actual role (an
  offer, not a caption).

No change to gating, dismissal, accept routing, or the wide-viewport corner-card placement below.

## Wide-viewport placement (≥768px)

Same placement change as `InstallPrompt` §13 (#4972) — the full-width bottom band becomes a quiet
corner card near the header at `min-width: 768px`. Same content, same two keys, one CSS breakpoint, no
new icon-only affordance. See `mockup.html` → *desktop, quiet corner placement*.

## API (the `.razor` half)

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| *(none)* | | | Reads the signed-in user id from the cascading `AuthenticationStateTask`, same pattern `MainLayout`/`FeedPage` already use (`TryGetUserId`, `ClaimTypes.NameIdentifier`). |

Injected: `IPasskeyPromptClient`, `IStringLocalizer<PublicResource>`, `NavigationManager`.

## Accessibility

`role="region"`, `aria-label` naming the offer; both keys are real `<button>`/anchor elements, ≥44px
touch target; AA contrast in both themes; dismissible by keyboard (Tab, Enter). No icon, so no
decorative-glyph accessibility concern.

## Out of scope

- The WebAuthn creation ceremony itself — owned entirely by `SecuritySettingsBody`/`PasskeyEndpoints`,
  unmodified by this task.
- The retired `secure-your-account` page (DEC-159; its spec is deleted) — its own DEC-120 scope was
  the post-registration reserve-authenticator offer for Telegram-only accounts specifically, a
  different surface with a different trigger (`TelegramSignInRegistration`'s
  `IsNewAccountRegistration` flag) and a different (client-count-of-one, shown-once) shape. This
  component is the "UI question for its own issue with its own canon" that spec's Purpose section
  named and deliberately left open.
