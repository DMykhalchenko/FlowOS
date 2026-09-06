# SecuritySettingsBody — spec (folded)

| field | value |
|---|---|
| **Type** | `SecuritySettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SecuritySettingsBody.razor` *(path corrected — canon-rot sweep #2460; the component is alive, only the recorded path was dead)* |
| **Status** | **folded** → see [`Profile`](../Profile/spec.md) |

Settings-drum CONTENT (linked accounts), not a primitive — see #1890.

This component is **not a separate blueprint** — its behaviour is documented under **[Profile](../Profile/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Personal info (#3887, instant-apply since #4718)

There was no way anywhere in the product to change your display name or phone number after
registration. Added as a new top section. **Originally native-POST** (this section used to read "same
row-law as Password below it, not a new pattern") — that was the exact defect #4718 found: the
page-level settings canon (#2132, `docs/ui/pages/me/settings/spec.md` / `docs/ui/pages/admin/settings/spec.md`)
ratified "no dock, no Save button, each row saves itself inline," and this section's own spec ratified
a `<button type="submit">Зберегти</button>` per row anyway — the same "two canons disagreeing" failure
`StudioSettingsBody`'s spec called out for its own prior bug (that spec's *Discrepancies* section).
**Now instant-apply**, matching `StudioSettingsBody`'s `OnField`/`DomainAction` shape: each
`FlowLineField`'s `OnValueChange` commits on blur/change, with no visible button. Unlike Password below,
neither write has a genuine technical reason to stay native-POST — see the *Personal info vs Password*
note below.

- **Display name** — `<FlowLineField Name="DisplayName">` commits via
  `AccountEndpoints.RenameFacetsAsync` (the same `internal static` helper the retired
  `/account/update-display-name` endpoint used, called directly from the component now instead of via
  HTTP), through `PractitionerClient.SetDisplayNameAsync`/`StudentClient.SetDisplayNameAsync`.
  `DisplayName` is **not** a person-level field: it lives separately on `PractitionerProfile.DisplayName`
  and `StudentProfile.DisplayName` (set once at Create/Provision, pre-#3887 — same shape as the avatar
  split #2666 fixed). The write updates **whichever of the two profiles the actor actually has**,
  best-effort — an actor with only one facet is not blocked by the other's absence, and an actor with
  neither (mid-onboarding) shows `no_profile` inline. It does **not** touch `PractitionerProfile.Slug` —
  slug stays the deliberate, separate `SetSlug` path, so a rename never silently breaks an existing
  `/p/{slug}` link. Any other domain rejection is netted through `DomainAction.TryAsync` (an uncaught
  rejection here would tear down the whole circuit, not just fail one request the way the retired HTTP
  endpoint's failure did).
  - **Bounded to the column, and the bound is the aggregate's (FlowOS#5217).** The field carries
    `MaxLength="@ProfileDisplayName.MaxLength"` — the same courtesy the register field has — but the
    attribute is not the guard: this row commits straight to the facet clients, so `SetDisplayName` on
    each aggregate is the only thing between a pasted name and a `character varying(200)` insert. Over
    the bound, the person reads the domain's own translated sentence («Ім'я задовге — щонайбільше 200
    символів.»), inline in `.flow-inline-message-error`, through the same `DomainAction.TryAsync` net as
    every other rejection. Before this, a longer name reached the insert and died as a
    `DbUpdateException` — a torn-down circuit, which on this row looks like the save doing nothing.
    The bound is checked on the **trimmed** value, the one that is stored, so padding is not length.
- **Phone number — READ-ONLY (FlowOS#5138 — reversed).** It was an editable, instant-apply
  `<FlowLineField Name="PhoneNumber" Type="tel">` committing via `UserManager.SetPhoneNumberAsync`, and
  under DEC-116/DEC-117 it must not be. `FlowOSUser.PhoneNumber` is no longer a contact field: it mirrors
  the **account key** in `UserName`, and a typed value written into one but not the other leaves the
  account lying about its own key — one number on screen, another one you sign in with.

  **The number changes by proving the new one, not by typing it.** That path already exists and is
  documented immediately below: the verification line mints a deep link and
  `ActorPhoneVerification.ConfirmAsync` **replaces** whatever the account carried with the number the
  channel vouched for. So this row loses nothing a person could do — it loses a way to make an unproven
  claim, which under DEC-116 could never become the key anyway. A reserve authenticator (email, Google,
  Meta) signs a person in but grants no right to move the key; that is the invariant #5138 exists for.

  **The row still renders, and says why it cannot be edited.** A field that silently becomes read-only —
  or vanishes — is a hidden door, not a closed one (#3842), and this is the case where that bites: when
  the platform bot is unconfigured the verification line below renders nothing at all, so without a
  stated reason here the person would face an uneditable number and no visible way to change it.

  The old behaviour's own rationale is kept here because it explains why the field could not simply stay:
  `SetPhoneNumberAsync` clears `PhoneNumberConfirmed` (#4788), which was correct for a typed claim and is
  exactly what made an edit here able to un-prove a key.
- **Key-gate banner** (#5153) — rendered ABOVE everything else in this body, and only while the
  account-key hard gate is holding this circuit here (`ShellGateState.HardGateActive` with
  `HardGateCategory == "security"`). It says three things in one breath: the rest of the product is
  locked, this is why, and here is what releases it — because they are one fact and splitting them is
  what made the first version unreadable.

  **Why it exists at all.** #5137 shipped the gate without one. The owner's first live look reported
  «не совсем понятно что требуется ввести номер телефона для разблокировки»: every category dimmed,
  the dock locked, and the only thing on screen about any of it was the 13px muted verification note
  below. That note was **correct as a footnote** about the row above it (#4823) and became the gate's
  only instruction by accident — a second job it was never styled, worded or positioned for. It states
  a FACT («номер не додано») where a REQUIREMENT was owed.

  Mirrors the disciplines gate's banner (`page-canon.md` §5, which now says the banner belongs to ANY
  hard gate rather than to that one category) — but **with its own CSS rules, not that page's**.
  `.guide`/`.gl` live in `Student/SettingsPage.razor.css`, and Blazor scopes CSS per component, so
  borrowing those class names here would give an *unstyled* element rather than an inherited one — the
  same trap this spec already records for `.sec-edit` (#4663, #4736).

- **Phone verification note** (#4823) — a line directly UNDER the phone row, not a section of its own: it
  is a fact about that row, and the person who has just typed a number is exactly who needs telling that a
  number is not proof of itself. Unverified → «Номер ще не підтверджено.» plus a `.sec-edit` text button
  («Підтвердити через Telegram») that mints a single-use code and navigates to the platform bot's deep
  link. Verified → a quiet confirmation line, no action.

  **Rendered whenever a bot exists to verify with — a stored number is NOT a precondition (#5137).** A
  stand where the platform bot is unconfigured shows nothing at all rather than a dead link
  (`IPlatformTelegramVerificationClient.IsAvailable`) — an unset bot is the normal state of every stand
  until an operator sets a token, not a fault. That half is unchanged.

  What changed is the *number* half, and it changed because DEC-116 made the phone the account
  **identifier**, confirmed by exactly one channel. Three facts make requiring a stored number wrong:

  - `IPlatformTelegramVerificationClient.IssueAsync` takes only a `PlatformActorId`. **The deep link
    never needed a number** — the dependency was historical, from when this line was conceived as a
    footnote about the row above it rather than as the door to the key.
  - `ActorPhoneVerification.ConfirmAsync` **replaces** whatever the account carried with the number
    Telegram vouched for. A number typed first is a value that will be overwritten seconds later, and
    by DEC-116 it could never have become the key anyway.
  - Measured on production 2026-09-05: **5 of 7 accounts carry no number at all.** Under #5137's gate
    those are exactly the people held here, so the precondition hid the only exit from precisely the
    people who could not leave without it. A gate whose door renders only for those who do not need it
    is a trap, not a gate.

  So the note carries **three** states, not two:

  | Account state | Line | Action |
  |---|---|---|
  | no number stored | «Номер не додано» — and it says the number will come *from* Telegram, so nothing is asked of the person first | «Підтвердити через Telegram» |
  | number stored, unconfirmed | «Номер ще не підтверджено.» | «Підтвердити через Telegram» |
  | confirmed | quiet confirmation line | none |

  The first row is new. Its copy must not ask the person to type anything: the whole point is that the
  number arrives as evidence, not as a claim.

  The action reuses this component's own `.sec-edit` rule rather than a class borrowed from elsewhere:
  Blazor scopes CSS per component, so a borrowed class is an *unstyled* class, not an inherited one
  (#4663, and #4736 where two adjacent CTAs rendered as one run-on word on production for exactly that).

  Why Telegram and not an SMS code: it is the only channel that costs nothing — Telegram vouches for the
  number itself, with no OTP — and it needs a **platform** bot because every studio bot is tenant-owned
  and a person may belong to no studio (ADR-0005, DEC-101).

- **Social media link** (FlowOS#4789) — `<FlowLineField Name="SocialMediaLink" Type="url" Required="false">`,
  rendered only when the host passes `ShowSocialMediaLink="true"` (today: only
  `Student/SettingsPage.razor` — client/student-only, owner ruling; Practitioner and Admin settings
  render this same shared body without the parameter, so the row is absent there). Commits via
  `UserManager.UpdateAsync` after `user.SetSocialMediaLink(...)`/`ClearSocialMediaLink()` — a person-level
  field on `FlowOSUser` (not split by facet, unlike Display name above), following `SocialMediaLink.TryCreate`
  (well-formed absolute http/https URL). **Additive-only, unlike Phone number**: a blank submit *clears*
  the field rather than being rejected as required — this field has no presence requirement anywhere, and
  never gates booking/enrollment.
- **Email address** (FlowOS#5015) — the account's own address, and the **second** row in this section that
  is native-POST rather than instant-apply (see *Personal info vs Password* below, which is no longer a
  one-member exception). Rendered as a `<form method="post" action="/account/change-email">` holding a
  `<FlowLineField Name="Email" Type="email">` pre-filled with the current address and a
  `.sec-edit` submit — the same shape the Password block below already uses inside this component.

  **The row asks for the current password, and this is the strictest gate in the section.** It is not
  symmetry with Password below — it is stricter than it looks, because this write moves the **login
  identifier**. Without it, a session an attacker merely holds is a complete and irreversible takeover
  with no knowledge of the password at all: POST the attacker's address → `UserName` moves with it →
  `UpdateSecurityStampAsync` signs the **owner** out of every other session while `RefreshSignInAsync`
  keeps the attacker in → the owner can no longer sign in, because the address they know is no longer the
  user name → password reset now delivers to the attacker. Every step but the first already existed; the
  first is the one this row would otherwise have added. Found in review of FlowOS#5015, before merge — the
  first draft asked only for an active session while `change-password` demanded `CurrentPassword`, an
  asymmetry that was **inverted**: the weaker gate sat in front of the stronger capability.

  An account with **no** password is asked for none — the same split `HandleChangePassword` makes between
  `ChangePasswordAsync` and `AddPasswordAsync`. A social-signup user has nothing to prove, the provider and
  the session *are* the credential, and demanding a password would lock them out of their own address
  permanently — which is the exact shape of defect this issue exists to fix.

  Three things then happen on one successful write, and none of them is optional:

  - **`UserName` does NOT move with `Email` (FlowOS#5135 — reversed).** It used to, and had to, while
    `FlowOSUser.CreatePlatformUser` set `UserName = email` at registration. Since DEC-116/DEC-117 the
    **account key is the phone**, and `UserName` carries it — so moving the address into it would destroy
    the key and leave the person unable to sign in by either, which is the very failure the old rule
    existed to prevent, produced by the old rule. `HandleLogin` is unchanged and needed no change:
    `PasswordSignInAsync` resolves by user name (`FindByNameAsync`), and now resolves a phone.

    The re-authentication above stays regardless. The address no longer moves the login identifier, but
    it still receives password-reset mail, so taking it over is still worth a password.
  - **`EmailConfirmed` clears**, because `UserManager.SetEmailAsync` clears it — the same clear-on-edit
    the phone row inherits from `SetPhoneNumberAsync` (#4788), and for the same reason: an address the
    person merely typed has not been proven. Per #4787 this drops them back behind the booking/enrollment
    gate until the new address is confirmed, **by design** — the alternative is a typed address inheriting
    the verified standing of the one it replaced.
  - **A fresh confirmation letter is sent to the NEW address** via `IEmailConfirmationMailer`, on the same
    `GenerateEmailConfirmationTokenAsync` path registration uses. A failed or unconfigured send does not
    fail the change (the address is already written and the account is real), mirroring
    `HandleRegister` — it logs at Error, exactly as `EmailConfirmationMailer` already does.

  **Duplicate addresses ARE an explicit check now (FlowOS#5135 — reversed).** They used to be Identity's
  own refusal, via `RequireUniqueEmail = true`. That flag is off, and not as a relaxation: with it on,
  Identity's `UserValidator` validates the email whenever the flag is set and rejects an empty one, so an
  **optional** email — which DEC-116/DEC-117 requires, the phone being the key — could not exist while it
  was true.

  So Identity no longer raises `DuplicateEmail` at all. Uniqueness moved to a **filtered unique index** on
  `NormalizedEmail` (`PlatformDbContext`), which two accounts without an address do not collide in, and
  `HandleChangeEmail` asks `FindByEmailAsync` before writing. Without that ask the write would reach the
  index and surface as a `DbUpdateException` — a 500 where the person should read «Ця пошта вже зайнята».
  `ClassifyEmailFailure` still nets `DuplicateUserName` to `email_taken` as a backstop.

- **Resend confirmation** (FlowOS#5015) — a line directly UNDER the email row, the same shape as the
  phone's verification note above it (#4823) and for the same reason: it is a fact about that row.
  Rendered **only while `EmailConfirmed` is false**; a confirmed address shows a quiet confirmation line
  and no action. The action is a native POST to `/account/resend-confirmation` — no payload at all, since
  the address is the signed-in account's own.

  **It is authenticated, and that is a design decision rather than a convenience.** An anonymous resend
  endpoint necessarily takes an address as input, which makes it both an account-enumeration oracle and a
  way to send mail to a stranger from FlowOS's domain. Registration signs the person in immediately
  (`HandleRegister` → `SignInAsync`), so the ordinary path — registered, letter arrived, link expired —
  is already authenticated in that browser. See the verify-email page spec for what the anonymous case
  gets instead.

- Personal-info fields are pre-filled with the current value (`Value="@_displayName"` /
  `Value="@_phoneNumber"` / `Value="@_socialMediaLink"` / `Value="@_email"`) read in `OnInitializedAsync`
  — unlike Password's fields, which always start blank.
- Save feedback is a group-level inline message (`_personalInfoMessage`/`_personalInfoIsError`), the same
  `flow-inline-message` convention `StudioSettingsBody`'s `_savedMessage`/`_saveError` uses — not the
  page's top-of-component `StatusMessage` banner, which stays reserved for the link/unlink/password
  redirect codes below (those still cross an HTTP round trip and need a query string to carry the result).

### Personal info vs Password — why some rows stayed native-POST and others didn't (#4718, extended #5015)

Both used to justify themselves as "the same row-law" — that shared justification is what let the
canon violation hide for as long as it did. They are **not** actually the same case:

- **Personal info (display name, phone) is a plain data write** — `SetDisplayNameAsync`/
  `SetPhoneNumberAsync` mutate a profile or an Identity field and nothing else. Both are already called
  from Blazor-interactive code elsewhere (the settings page itself resolves these clients), so calling
  them from an event handler on this circuit carries no new risk.
- **Password is different: a successful change bumps the Identity `SecurityStamp`**, and
  `AccountEndpoints.HandleChangePassword` calls `SignInManager.RefreshSignInAsync(user)` immediately
  after, specifically to keep *this* session's auth cookie valid (the stamp bump invalidates every other
  session's cookie — refreshing this one is what stops the person who just secured their account from
  being signed out of it). Re-issuing a cookie is an HTTP-response-level `Set-Cookie` write, which a
  Blazor Server circuit cannot reliably perform once past the initial connection handshake. Native POST
  stays for Password because of this concrete constraint, not because "it was always the pattern."
- **Email is the second member of Password's carve-out, not a third pattern** (#5015). `UserManager.SetEmailAsync`
  bumps the `SecurityStamp` through Identity's own `UpdateSecurityStampInternal`, exactly as
  `ChangePasswordAsync` does — so the same `SignInManager.RefreshSignInAsync(user)` is required
  immediately after, and for the same reason: without it the person who just corrected their address is
  signed out of the session they corrected it from. That refresh is an HTTP-response-level `Set-Cookie`
  write, which a Blazor Server circuit cannot reliably perform past the handshake. **The test for this
  carve-out is "does the write bump the security stamp", not "does it feel important"** — display name and
  phone do not, email and password do. Anything added to this section later gets asked the same question
  rather than inheriting either answer.
- Deliberately **not** propagated to `CRM.Client` (the studio's own record of the person): per DEC-032
  anti-capture, a client's studio-facing name/phone is never set unilaterally by the platform identity —
  it stays the studio's own editable copy.

**The password row's `AddPasswordAsync` branch 400'd unconditionally until #5138** — found verifying
that task's own, separate "secure your account" screen, which posts to this same endpoint. The row
correctly omits the `CurrentPassword` `FlowLineField` when `_hasPassword` is false (there is nothing to
type into it — see the split above), but `ChangePasswordRequest`'s Blazor form-data binder requires
that key present in the POST body regardless of C#-level nullability or a default value; omitting the
field entirely threw `BadHttpRequestException: Missing required value for constructor parameter
'CurrentPassword'` before `HandleChangePassword` ever ran. Fixed by rendering a hidden, always-empty
`CurrentPassword` field in that branch instead of nothing — the row's visible behaviour is unchanged,
only the request the browser was actually sending.

| param | code | meaning |
|---|---|---|
| `ok` | `display_name` | display name changed |
| `ok` | `phone_number` | phone number changed |
| `error` | `display_name_required` · `phone_number_required` | blank submit |
| `error` | `no_profile` | actor has neither a Practitioner nor a Student profile to rename |
| `error` | `phone_number_invalid` | failed `PhoneNumber.TryCreate` (8–15 digits) |

## Status-banner codes

The one contract this component owns that lives nowhere else: `AccountEndpoints`' link/unlink handlers
redirect to `/account/settings/security?…`, and the banner is rendered from that query string
(`[SupplyParameterFromQuery]` — see the [page spec](../../pages/account/settings/security/spec.md), which
exists so the query string survives the hop). Adding a redirect code without adding it here renders **no
banner at all** — a silent success or a silent failure.

| param | code | meaning |
|---|---|---|
| `success` | `linked` · `facebook_linked` | account linked (#3349) |
| `success` | `unlinked` · `facebook_unlinked` | account unlinked |
| `error` | `link_failed` · `facebook_link_failed` | linking did not complete (#3349) |
| `error` | `link_unavailable` · `facebook_link_unavailable` | the provider is not configured on this deployment (#3842) |
| `error` | `last_credential` | refused — it is the only way in |
| `info` | `already_linked` · `facebook_already_linked` | nothing to do |
| `info` | `not_linked` · `facebook_not_linked` | nothing to unlink |
| `ok` | `password` | password changed (#2649) |
| `ok` | `email` | email changed; `EmailConfirmed` cleared and a fresh letter sent to the new address (#5015) |
| `ok` | `confirmation_sent` | confirmation letter re-sent to the current address (#5015) |
| `error` | `email_required` | blank submit (#5015) |
| `error` | `email_invalid` | Identity refused the address as malformed (#5015) |
| `error` | `email_taken` | another account already holds it — `DuplicateEmail`/`DuplicateUserName` (#5015) |
| `error` | `email_unchanged` | submitted the address it already has; nothing was written and no letter sent (#5015) |
| `error` | `password_incorrect` | re-authentication failed — asked only of an account that has a password (#5015) |
| `error` | `confirmation_send_failed` | the address was **not** changed — the send is only reported this way for a *resend*, where sending is the entire act (#5015) |

The `linked`/`link_failed` pair arrived with #3349, which is also when linking first worked: the callback
route both link handlers redirect to was mapped nowhere, so every attempt ended on a 404 and no success
code was ever needed.

## Provider rows — three honest states (#3842)

A provider row has **three** states, not two, because a provider can be absent from the deployment
entirely. Whether the provider is *available* is not a property of the user — it is whether
`AddSocialProviders` registered that scheme, which it does only when `Auth:Social:Google:ClientId` /
`Auth:Social:Facebook:AppId` is set. Resolve it the way `SignInPage` already does: ask
`IAuthenticationSchemeProvider` whether a scheme of that name exists.

| state | condition | trailing action | detail |
|---|---|---|---|
| **linked** | the user has a login for this provider | unlink POST (`sec-edit--danger`) | `SecuritySettings.Linked` |
| **connectable** | not linked · scheme registered | link POST (`sec-edit`) | `SecuritySettings.NotLinked` |
| **unavailable** | not linked · scheme **not** registered | **none** — the trailing slot is empty | `SecuritySettings.ProviderUnavailable` |

The row still renders in the unavailable state rather than disappearing. A provider that vanishes from the
list answers "is Google linked?" with silence, which reads as *no such feature* — the detail line is the
honest answer, and it is where the row-law already puts state.

Two rules the table encodes rather than leaves to inference:

- **Linked outranks unavailable.** A user who linked Google while it was configured must still be able to
  *unlink* after the credentials are pulled — unlinking removes a stored binding and never touches the
  provider, so it cannot fail for a missing scheme. Gating the whole row on configuration would strand
  that binding permanently.
- **A hidden button is not a closed door.** The rows above are what a person sees; the endpoints behind
  them are reachable by URL regardless, so `AccountEndpoints` guards the scheme itself at every
  `Results.Challenge` site and redirects with the `*_link_unavailable` codes above. #3842 was exactly this
  gap in the other direction: `SignInPage` had hidden its buttons since #988, while
  `/account/google-challenge` stayed anonymous, live, and 500-ing.
