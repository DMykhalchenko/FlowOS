# SecuritySettingsBody — spec (folded)

| field | value |
|---|---|
| **Type** | `SecuritySettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SecuritySettingsBody.razor` *(path corrected — canon-rot sweep #2460; the component is alive, only the recorded path was dead)* |
| **Status** | **folded** → see [`Profile`](../Profile/spec.md) |

Settings-drum CONTENT (linked accounts), not a primitive — see #1890.

This component is **not a separate blueprint** — its behaviour is documented under **[Profile](../Profile/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Personal info (#3887)

There was no way anywhere in the product to change your display name or phone number after
registration. Added as a new top section, same native-POST row-law as **Password** below it (not a new
pattern) — the value can be rejected server-side, and a full-page round trip is how every identity edit on
this component already reports that.

- **Display name** — `<FlowLineField Name="DisplayName">` POSTs to `/account/update-display-name`.
  `DisplayName` is **not** a person-level field: it lives separately on `PractitionerProfile.DisplayName`
  and `StudentProfile.DisplayName` (set once at Create/Provision, pre-#3887 — same shape as the avatar
  split #2666 fixed). The endpoint updates **whichever of the two profiles the actor actually has**,
  best-effort — an actor with only one facet is not blocked by the other's absence, and an actor with
  neither (mid-onboarding) gets `no_profile`. It does **not** touch `PractitionerProfile.Slug` — slug stays
  the deliberate, separate `SetSlug` path, so a rename never silently breaks an existing `/p/{slug}` link.
- **Phone number** — `<FlowLineField Name="PhoneNumber" Type="tel">` POSTs to
  `/account/update-phone-number`. Lives on `FlowOSUser.PhoneNumber` (ASP.NET Identity's own field) — a
  person-level value already, no split to fix. No re-verification step: `SetPhoneNumberAsync` clears
  `PhoneNumberConfirmed`, which is correct (nothing confirms phones yet), not a regression.
- Both fields are pre-filled with the current value (`Value="@_displayName"` / `Value="@_phoneNumber"`)
  read in `OnInitializedAsync` — unlike Password's fields, which always start blank.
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
