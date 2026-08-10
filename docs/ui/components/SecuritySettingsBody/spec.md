# SecuritySettingsBody — spec (folded)

| field | value |
|---|---|
| **Type** | `SecuritySettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SecuritySettingsBody.razor` *(path corrected — canon-rot sweep #2460; the component is alive, only the recorded path was dead)* |
| **Status** | **folded** → see [`Profile`](../Profile/spec.md) |

Settings-drum CONTENT (linked accounts), not a primitive — see #1890.

This component is **not a separate blueprint** — its behaviour is documented under **[Profile](../Profile/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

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
