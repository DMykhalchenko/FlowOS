# Messenger settings (`/admin/settings/messenger`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings/messenger` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/Messenger/MessengerSettingsPage.razor` |
| **Layout** | `AdminDisciplineGateLayout` (folder default, not overridden). Mirrors `/admin/settings/telegram`'s own gate behaviour — see that page's spec for the redirect mechanics. |
| **Auth** | staff (`[Authorize(Policy = StudioStaff)]`, inherited from `Admin/_Imports.razor`) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing, when it renders at all) |
| **Mockup** | `mockup.html` in this folder — the `MessengerSettingsBody` render as it appears inside `/admin/settings`'s `messenger` category, kept here for the same reason the Telegram folder keeps one (a redirect page has nothing of its own to mock, but the surface it redirects to does). |
| **Эталон** | TRC-INT-001, TRC-INT-002 |
| **Status** | shipped (#3709) |

## Purpose

Not a content-rendering page. `/admin/settings/messenger` is a **deep-link fallback**, the same shape as `/admin/settings/telegram` (#1890): connecting/disconnecting a studio's Facebook Page / Instagram professional account for outbound Messenger notifications (`MessengerSettingsBody`) lives only inside `/admin/settings` (the ring/`SettingsShell` surface, `messenger` category). This route exists so external/legacy links keep resolving; on load it immediately client-side-navigates to `/admin/settings?active=messenger`.

## Component inventory

- `MessengerSettingsBody` (`src/Web/FlowOS.Web/Components/Shared/Settings/MessengerSettingsBody.razor`) — rendered by `SettingsPage.razor`'s `messenger` case, not by this route directly.

## `MessengerSettingsBody` — states and behaviour

Follows the flat/line canon (component-canon §1.3/§2/§4a) — the twin of `TelegramSettingsBody` (bot connect/disconnect) and `IntegrationsSettingsBody` (per-provider status rows). One section per `MessengerSurface` (Facebook, Instagram), **always both, rendered unconditionally** — a tenant with no connection for a surface says so explicitly (`MessengerSettings.StateNotConnected`), never by omitting the row (AC2's honesty requirement, matching #2671's "honest absence, not silence" rule already established for Telegram).

Above the per-surface sections sits one **deployment-level** state (#3970), because the Meta App is one shared FlowOS app for every tenant (DEC-064) and its absence disables both surfaces at once rather than either of them individually:

- **Meta app not configured** (`Meta:AppId` **or** `Meta:AppSecret` blank — the dialog carries the ID, the code-for-token exchange is signed with the secret, and the two are supplied from different places, so half-configured is a state that actually occurs) — a `flow-inline-message flow-inline-message-error` note (`MessengerSettings.NotConfigured`) renders above the intro, and **no surface offers its Connect link**. Both surface sections still render their status rows unchanged (AC2's honesty rule is about the surface's own state, which is genuinely "not connected"); what is withdrawn is only the affordance that cannot succeed. The reason is stated once, at the altitude the condition actually lives at, rather than repeated per surface.

  Rendering the link anyway is what #3970 reported: the dialog URL carried `client_id=` (empty), and Facebook answered «Недійсний ідентифікатор додатка» on **its own domain**, past every FlowOS surface that could have explained it. Withdrawing the link is *not* the fix on its own — `/connect/messenger-page/{surface}/start` is a plain authorized GET that a bookmark or a stale tab still reaches, so the endpoint refuses independently (below). This is #3842's ruling for the social sign-in doors, applied to the door it did not cover: *a hidden button is not a closed door*.

Per-surface states:
- **NotConnected** — status row shows the not-connected label; the action slot renders a `<a href="/connect/messenger-page/{surface}/start">` link (full-page navigation, not `@onclick` — a Meta consent dialog cannot open from inside a Blazor click handler, the same reason `NotificationsSettingsBody`'s person-binding row does this). Suppressed while the deployment-level state above is active.
- **Connected** — status row shows connected; the action slot renders a destructive "Disconnect" `FlowButton` wired to `IMessengerAdminClient.DisconnectAsync`.
- **Degraded** — status row shows degraded plus a second `k`/`v` row with the stored `DegradeReason` (never invented — sourced from `MessengerPageConnection.DegradeReason`, set by `MarkMessengerPageDegradedHandler`, not yet wired to any caller as of #3709 — the state exists in the domain and this row will show it once #3710's dispatcher starts marking connections degraded on send failure). Action slot is the same Disconnect button as Connected (disconnecting a degraded connection is still a valid transition, per `MessengerPageConnection.Disconnect`).

Loading: `_statuses is null` renders a single "Loading…" line in place of both group sections (unlike Telegram's known gap — see that page's Discrepancies — this component does not render the not-connected action slot underneath the loading text, because the whole status block, not just part of it, is gated on `_statuses is null`).

Tenant resolution: `TenantIntegrationAdminEndpoints.TryGetTenantId` on the cascaded `AuthenticationState`, same as `TelegramSettingsBody`/`IntegrationsSettingsBody`. `_forbidden` renders the shared `flow-panel flow-state-panel` access-unavailable block.

## Behaviour (this route)

- Inherits `AdminDisciplineGateLayout` — if the tenant's discipline gate is active, the layout redirects to `/admin/settings/disciplines` before this page's `OnInitialized` runs. Otherwise `OnInitialized` calls `Nav.NavigateTo("/admin/settings?active=messenger")`.
- No query-string forwarding — no inbound param this route needs to carry through.
- Not this route's concern, but named here so the OAuth round-trip is traceable end to end: `/connect/messenger-page/{surface}/callback` (staff-authorized, `TenantIntegrationAdminEndpoints.PolicyName`) redirects back to `/admin/settings?active=messenger&messenger=connected|error|unconfigured` on completion, and `error` additionally carries `&reason=declined|session|refused` (#5626) — a different query param (`messenger=`) than the category param (`active=messenger`), matching the pattern `/connect/messenger/{surface}/callback` already established for #3708's person-binding flow against `/me/settings?active=notifications&messenger=…`.
- **`/connect/messenger-page/{surface}/start` refuses on an unconfigured deployment (#3970)** — a blank `Meta:AppId` redirects to `…&messenger=unconfigured` instead of building a `client_id=`-empty dialog URL. The same guard runs on `/callback`, which cannot exchange a code without the App ID either.
- **`error`'s `reason` (#5626) — three causes that used to collapse into one sentence, and differ in whether a retry can ever work:**
  - `declined` — Meta itself returned an `error` query param (the admin closed the consent dialog, or Meta's own screen refused before redirecting back at all — a domain not in the app's App Domains list never reaches this callback and shows Meta's own error page instead, so `declined` here means Meta redirected back saying no, not every way Meta can say no). A retry can work if the admin changes their mind.
  - `session` — the OAuth `state` is missing, does not match the cookie, or `code` is absent: a stale link, a link opened in a different browser/session than it started in, or the ten-minute state cookie expired. A plain retry (click Connect again, complete the dialog promptly) can work.
  - `refused` — the code-for-token exchange or Page lookup itself failed (`CompleteMessengerPageConnectHandler` threw) — no manageable Page on the admin's account, or Graph API rejected the exchange. A retry with the same admin and the same Meta App configuration will not succeed; this needs the platform admin to look at the Meta App itself (App Domains, product setup — see `docs/operations/meta-integrations-setup.md`).
- **`MessengerSettingsBody` reads the `messenger=` and `reason=` params (#3970, #5626).** It renders `connected` as a success line and `error` as an error line whose text depends on `reason` (falling back to the pre-#5626 generic text when `reason` is absent or unrecognized — an older bookmarked callback URL, or a failure that never reaches this component at all, such as Meta's own dialog error page) — the outcome of the round-trip was previously discarded, so a refused connect returned the admin to a settings page that said nothing at all. `unconfigured` renders no separate line: the standing deployment-level note above already carries that text, and stating it twice on one screen is noise. The row's own state (`NotConnected` → `Connected`) remains the durable signal after the redirect's fresh page load.

  The param is **consumed** — replaced out of the URL after the first interactive render — because nothing else strips it (the category switch only mutates a field). Left in place it would re-announce «Сторінку підключено» on every re-entry to the category, including after the admin has since disconnected. The strip deliberately does *not* happen where the param is read: `NavigateTo` throws a redirect during the prerender pass, which reloads the page without the param and discards the message before anyone sees it (measured live, #3970).

## Required states (page-canon §8)

N/A — the route itself never renders content; see `MessengerSettingsBody`'s states above for the surface that actually does.

## Discrepancies / backlog

- ~~**A host inside the disciplines hard gate never sees the `messenger=` message.**~~ **Fixed #3978** — `SettingsPage` now reads the `messenger=` param itself and states the outcome above the ring whenever the resolved category is not `messenger`. See that page's spec for the rule; the gate is unchanged (the requested category still does not open). The reproduction the bug report lacked is `AdminSettingsPageTests.HardGated_MessengerConnectResult_IsStatedOnTheGatedPage`.

- **Page selection is "first Page wins," not admin choice.** `CompleteMessengerPageConnectHandler` connects whichever Page is first in `GET /me/accounts`'s response for the consenting admin — no in-app picker. A studio managing several Pages cannot choose which one connects without granting OAuth consent from an account that manages only the intended Page. Same simplification `MessengerConnectClient` already applies to surface selection (#3708); no design exists yet for a multi-page studio (#3709 open item, named in the handler's own comment).
- **No page display name shown.** `MessengerPageConnection` stores only the opaque `MetaPageId`, not the Page's name — `MessengerSettingsBody` therefore cannot show *which* Page is connected, only that one is. Telegram's equivalent row shows `@BotUsername`; there is no analogous field here yet.
- **Degraded state is not currently reachable in production** — `MarkMessengerPageDegradedHandler` exists (#3706) but nothing calls it until #3710's dispatcher ships. The UI branch above is written and testable now so #3710 does not also need a UI change.
