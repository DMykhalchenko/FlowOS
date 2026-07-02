# Telegram settings (`/admin/settings/telegram`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings/telegram` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/Telegram/TelegramSettingsPage.razor` |
| **Layout** | `AdminDisciplineGateLayout` (folder default — no chrome of its own, nests `MainLayout`; redirect-gates on disciplines being set) |
| **Auth** | staff (`[Authorize(Policy = StudioStaff)]`, inherited) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Connect/disconnect a studio's own Telegram bot for notifications (the tenant-facing counterpart to the platform-level Telegram integration). Reached from the `/admin/settings` hub's "Telegram" card.

## Component inventory

`flow-admin-page` header shell. Status block: a `<dl>` definition list (state · bot username · webhook URL). `FlowForm`/`FlowField`/`FlowInput` (password type) for the bot-token connect form. `FlowButton` for Connect / Disconnect (destructive style for disconnect).

## Behaviour

- On load: resolves tenant; forbidden panel if none.
- Fetches bot status (`TelegramClient.GetStatusAsync`). If connected, shows state/bot username/webhook and a Disconnect button. If not connected (or status fetch hasn't resolved), shows the connect form instead.
- Connect: posts the bot token; on success clears the token field and shows a success message with the bot username; on failure maps a small set of known error codes to specific copy (invalid token, webhook registration failed, banned) with a generic fallback for anything else.
- Disconnect: destructive-styled button, reloads status on success.

## Required states (page-canon §8)

| State | Present? | How |
|---|---|---|
| forbidden (403) | ✅ | Same `_forbidden` panel pattern as `../studio`. |
| initial loading | partial | Status fetch has no visible loading indicator of its own — the page renders the connect-form branch (`_status is null`) while the fetch is in flight, which is visually identical to the genuine "not connected" state. A user briefly sees "connect a bot" even if one is already connected, until the fetch resolves. |
| mutation pending | ✅ | `_isLoading` disables Connect/Disconnect and swaps their label to an in-progress verb ("Connecting…"/"Disconnecting…"). |
| mutation success | ✅ | Inline success message naming the connected bot, or a disconnect-confirmation message. |
| mutation failure | ✅ | Four distinct mapped error messages (invalid token / webhook failed / banned / generic) — better per-cause coverage than most of this facet's other forms. |
| validation failure | partial | Connect button is disabled client-side while the token field is empty (`CanConnect`), but there's no inline per-field validation message — the button simply stays disabled. |

## Discrepancies / backlog

- **Loading state is indistinguishable from "not connected."** Unlike `../studio` (explicit `_settings is null` → "Loading…" text) or `../disciplines` (`_loading` flag → "Loading…"), this page has no loading flag for the status fetch at all — `_status is null` is used both while the fetch is in flight and as the genuine empty/disconnected state. Worth a real loading flag so a connected studio doesn't flash a "connect your bot" form on every page load.
- Bot token field is a plain password input with a placeholder example (`1234567890:ABC...`) — no inline format hint beyond the placeholder; acceptable given the token is opaque, but the placeholder disappears once the user starts typing (no persistent format hint), a minor UX nit.
