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

Per-surface states:
- **NotConnected** — status row shows the not-connected label; the action slot renders a `<a href="/connect/messenger-page/{surface}/start">` link (full-page navigation, not `@onclick` — a Meta consent dialog cannot open from inside a Blazor click handler, the same reason `NotificationsSettingsBody`'s person-binding row does this).
- **Connected** — status row shows connected; the action slot renders a destructive "Disconnect" `FlowButton` wired to `IMessengerAdminClient.DisconnectAsync`.
- **Degraded** — status row shows degraded plus a second `k`/`v` row with the stored `DegradeReason` (never invented — sourced from `MessengerPageConnection.DegradeReason`, set by `MarkMessengerPageDegradedHandler`, not yet wired to any caller as of #3709 — the state exists in the domain and this row will show it once #3710's dispatcher starts marking connections degraded on send failure). Action slot is the same Disconnect button as Connected (disconnecting a degraded connection is still a valid transition, per `MessengerPageConnection.Disconnect`).

Loading: `_statuses is null` renders a single "Loading…" line in place of both group sections (unlike Telegram's known gap — see that page's Discrepancies — this component does not render the not-connected action slot underneath the loading text, because the whole status block, not just part of it, is gated on `_statuses is null`).

Tenant resolution: `TenantIntegrationAdminEndpoints.TryGetTenantId` on the cascaded `AuthenticationState`, same as `TelegramSettingsBody`/`IntegrationsSettingsBody`. `_forbidden` renders the shared `flow-panel flow-state-panel` access-unavailable block.

## Behaviour (this route)

- Inherits `AdminDisciplineGateLayout` — if the tenant's discipline gate is active, the layout redirects to `/admin/settings/disciplines` before this page's `OnInitialized` runs. Otherwise `OnInitialized` calls `Nav.NavigateTo("/admin/settings?active=messenger")`.
- No query-string forwarding — no inbound param this route needs to carry through.
- Not this route's concern, but named here so the OAuth round-trip is traceable end to end: `/connect/messenger-page/{surface}/callback` (staff-authorized, `TenantIntegrationAdminEndpoints.PolicyName`) redirects back to `/admin/settings?active=messenger&messenger=connected|error` on completion — a different query param (`messenger=`) than the category param (`active=messenger`), matching the pattern `/connect/messenger/{surface}/callback` already established for #3708's person-binding flow against `/me/settings?active=notifications&messenger=…`. `MessengerSettingsBody` does not currently read this param to show a "just connected" transient message — it relies on the row's own state (`NotConnected` → `Connected`) after the redirect's fresh page load, same as `TelegramSettingsBody` does for its own connect flow.

## Required states (page-canon §8)

N/A — the route itself never renders content; see `MessengerSettingsBody`'s states above for the surface that actually does.

## Discrepancies / backlog

- **Page selection is "first Page wins," not admin choice.** `CompleteMessengerPageConnectHandler` connects whichever Page is first in `GET /me/accounts`'s response for the consenting admin — no in-app picker. A studio managing several Pages cannot choose which one connects without granting OAuth consent from an account that manages only the intended Page. Same simplification `MessengerConnectClient` already applies to surface selection (#3708); no design exists yet for a multi-page studio (#3709 open item, named in the handler's own comment).
- **No page display name shown.** `MessengerPageConnection` stores only the opaque `MetaPageId`, not the Page's name — `MessengerSettingsBody` therefore cannot show *which* Page is connected, only that one is. Telegram's equivalent row shows `@BotUsername`; there is no analogous field here yet.
- **Degraded state is not currently reachable in production** — `MarkMessengerPageDegradedHandler` exists (#3706) but nothing calls it until #3710's dispatcher ships. The UI branch above is written and testable now so #3710 does not also need a UI change.
