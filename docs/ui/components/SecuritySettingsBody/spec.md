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
- **Phone number** — `<FlowLineField Name="PhoneNumber" Type="tel">` commits via
  `UserManager.SetPhoneNumberAsync` directly (already injected on this component). Lives on
  `FlowOSUser.PhoneNumber` (ASP.NET Identity's own field) — a person-level value already, no split to fix.
  No re-verification step **in the field itself**: `SetPhoneNumberAsync` clears `PhoneNumberConfirmed`,
  which is correct — a number the person merely typed has not been proven. That clearing stopped being
  incidental in #4788, when phones started being confirmed for real; it is now what keeps a typed number
  from inheriting the verified status of the one it replaced, so **editing here drops the person back
  behind the booking gate, by design**. `IdentityResult` failure is not an exception, so this write is
  netted inline (its own `if (!result.Succeeded)` check) rather than through `DomainAction`, which only
  catches `InvalidOperationException`.
- **Phone verification note** (#4823) — a line directly UNDER the phone row, not a section of its own: it
  is a fact about that row, and the person who has just typed a number is exactly who needs telling that a
  number is not proof of itself. Unverified → «Номер ще не підтверджено.» plus a `.sec-edit` text button
  («Підтвердити через Telegram») that mints a single-use code and navigates to the platform bot's deep
  link. Verified → a quiet confirmation line, no action.

  **Rendered only when there is both a number to verify and a bot to verify it with.** A stand where the
  platform bot is unconfigured shows nothing at all rather than a dead link
  (`IPlatformTelegramVerificationClient.IsAvailable`) — an unset bot is the normal state of every stand
  until an operator sets a token, not a fault.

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
- Personal-info fields are pre-filled with the current value (`Value="@_displayName"` /
  `Value="@_phoneNumber"` / `Value="@_socialMediaLink"`) read in `OnInitializedAsync` — unlike Password's
  fields, which always start blank.
- Save feedback is a group-level inline message (`_personalInfoMessage`/`_personalInfoIsError`), the same
  `flow-inline-message` convention `StudioSettingsBody`'s `_savedMessage`/`_saveError` uses — not the
  page's top-of-component `StatusMessage` banner, which stays reserved for the link/unlink/password
  redirect codes below (those still cross an HTTP round trip and need a query string to carry the result).

### Personal info vs Password — why one stayed native-POST and the other didn't (#4718)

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
- Deliberately **not** propagated to `CRM.Client` (the studio's own record of the person): per DEC-032
  anti-capture, a client's studio-facing name/phone is never set unilaterally by the platform identity —
  it stays the studio's own editable copy.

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
