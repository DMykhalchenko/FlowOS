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
| `error` | `last_credential` | refused — it is the only way in |
| `info` | `already_linked` · `facebook_already_linked` | nothing to do |
| `info` | `not_linked` · `facebook_not_linked` | nothing to unlink |
| `ok` | `password` | password changed (#2649) |

The `linked`/`link_failed` pair arrived with #3349, which is also when linking first worked: the callback
route both link handlers redirect to was mapped nowhere, so every attempt ended on a 404 and no success
code was ever needed.
