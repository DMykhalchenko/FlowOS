# TelegramSettingsBody — spec

| field | value |
|---|---|
| **Type** | `TelegramSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/TelegramSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §1.3 (lines, not boxes) · §2 (line field / status rows) · §4 (status, grouped actions, confirmation dialogs) · §4a (settings — inline-saving line-rows, no dock) |
| **Vocabulary** | Settings *(drum-cell body — the «Telegram» category detail)* |
| **Related page** | [`../../pages/admin/settings/telegram/spec.md`](../../pages/admin/settings/telegram/spec.md) (`/admin/settings/telegram` deep-link fallback host) |
| **Primitives** | [`FlowLineField`](../FlowLineField/spec.md) · [`FlowButton`](../FlowButton/spec.md) · [`AssistRow`](../AssistRow/spec.md) |
| **Board** | `canvas/Integrations.html`, `canvas/MsgTelegram.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Issue** | #4529 (this spec — first component-level canon for this body; #4527/#4528 shipped the application/infrastructure it now calls). Parent #4504. |
| **Status** | **shipped** (Status/Connect/Disconnect sections, #1890/#2193) + **new** (Announcement channels section, this issue) |

The **Telegram bot connect/status body**: the controls-only detail rendered inside the §4a settings surface when the **«Telegram»** category is active (and the `/admin/settings/telegram` deep-link fallback). Flat/line canon throughout — tonal-hairline sections + key/value status line-rows, no boxed `.flow-panel` form cards. The twin of `StudioSettingsBody`/`PublicCalendarFeedSettingsBody` in this respect.

**This is the canon this component was missing.** The page spec previously flagged: *"No component-level spec for TelegramSettingsBody exists yet — flagging it here so it isn't silently lost from canon."* This file resolves that gap; the page spec's discrepancy note is updated to point here instead of restating the gap.

## Sections (in render order)

### 1. Status (shipped, #1890/#2193)

Key/value line-rows (`.tsb-row`): **State** (localized, never the raw enum — #2023), **Bot** (`@username`), **Webhook** (URL, `<code>`). Loading renders `.tsb-loading` text while `_status is null`. When connected, a single destructive `FlowButton` («Disconnect Bot», `Style="Destructive"`, icon `link_off`) — **no confirm step**: disconnecting is one press to reverse (Connect again), matching `PublicCalendarFeedSettingsBody`'s Логотип-removal precedent (§4a: the consequential-action sheet is reserved for what repeating the action cannot undo).

### 2. Connect (shipped, #1890/#2193)

Rendered only when `_status is null || !_status.IsConnected`. A `FlowLineField` (password type) for the bot token + intro copy linking to `@BotFather`, `FlowButton` («Connect»). Errors map domain codes (`telegram.bot.invalid_token` etc.) to localized copy — never the raw code.

**Known gap, carried forward unresolved by this issue** (out of scope — flagged in the page spec, not fixed here): while `_status` is in flight, this section and the Status section's loading text render simultaneously for an already-connected studio, because this section's gate (`_status is null || !_status.IsConnected`) treats "loading" and "not connected" as the same condition. Tracked at the page-spec `Discrepancies` list.

### 3. Announcement channels (new, #4529)

Rendered **only when `_status?.IsConnected == true`** — per #4504, a group is registered by adding the studio's own *already-connected* bot to it, so an unconnected bot has nothing to register. One more `.tsb-grp` section, positioned after Status (Connect never renders alongside it, since both gate on the same `IsConnected` flag in opposite directions).

**Layout** — a header (label + hairline, matching every other `.tsb-grp`), an intro line explaining the feature, a **Generate code** action, then the list of registered channels.

- **Generate code.** A `FlowButton` (icon `send`) calling `IssueTelegramGroupLinkCodeCommand`. On success, an inline result block appears **below the button, in the same section** (never a toast — the code must stay on screen to be copied): the code itself, a short instruction line, and a copy-pasteable `/confirm <code>` string with a copy-to-clipboard control reusing the shared `share.js` `shareOrCopy` module (the same primitive `PublicCalendarFeedSettingsBody`'s subscribe-URL copy already uses — no new clipboard mechanism invented). Busy state disables the button and swaps its label to "Generating…" (§4a mutation-pending convention).
- **Channel list.** `ListTelegramAnnouncementChannelsQuery`, filtered client-side to `Status == Active` (the query itself returns revocation history too, for a future audit view — out of scope here; this section shows only what a host can currently act on). Each channel is an `AssistRow` (icon `bell`, Title = `ChatTitle` or a fallback string when null, Detail = registration date) with a trailing destructive row-action («Revoke», `.tsb-row-action.destructive`, matching `PublicCalendarFeedSettingsBody`'s `.pcf-row-action.destructive` — same primitive, `tsb-` prefixed instead of introducing a third one-off class family).
- **Revoke — confirm-before-destructive (native `<dialog>`, no `window.confirm`).** Unlike the calendar feed's reversible Regenerate (two-press inline warning) or the Логотип removal (no confirm at all, one press away), revoking a channel is **not** cheaply reversible by repeating the action: undoing it means physically returning to the Telegram group and pasting a fresh `/confirm <code>` — a real-world act outside the app, per row, in a list that can hold several rows at once (an inline warning above one row among many is exactly the ambiguity §4a's dialog carve-out exists for). This earns the **§4 confirmation dialog** (component-canon §4/§10: "modal dialogs are not primary workflow containers; confirmation dialogs are allowed for destructive or irreversible actions only... confirmation copy must name the resource and consequence"). Implemented as a plain native `<dialog>` (promoted with a small shared `showModal()`/`close()` JS helper — the same top-layer mechanism `FlowUpload`'s crop step already established, generalised into its own tiny module since this is the second call site), never `window.confirm` (no styling, no localization, blocks the render thread). **Bottom sheet on phone, centered from tablet up (`min-width: 768px`)** — the same breakpoint and shape `FlowUpload`'s `.fu-sheet` already uses (mobile-first ergonomics: a destructive decision sits in the thumb zone, not centered where a phone's thumb cannot reach both the content and the confirm key at once). Copy names the channel (`ChatTitle` or its fallback) and the consequence (announcements stop; re-registering needs a new code). Cancel / Revoke (destructive) keys. On confirm: mutation-pending (row + dialog disable), the row is removed from the list on success, an inline error is kept on failure so the host can retry without re-opening the dialog.
- **States.** `loading` — quiet line-skeleton text (`.tsb-loading`, matching Status's own loading text) while the list is in flight. `empty` — a friendly message + no separate action (Generate code above is already the one relevant next step). `partial-failure` — the Generate/Connect/Status sections keep working; a failed channel-list load shows an inline error with no channels listed (never crashes the surface — same net every write here already uses, `try/catch` around the client call, never left unguarded per #2715's lesson one component over). `mutation-pending` — Generate button disables while issuing; a row's Revoke disables (and the confirm dialog's own Revoke key disables) while revoking. `validation-failure` — not applicable; neither mutation here takes a user-typed field (the code and revoke are argument-free from the UI's perspective).

## API

Self-contained — no presentational parameters, unchanged from today.

| Parameter | Type | Purpose |
|---|---|---|
| `AuthenticationStateTask` | `[CascadingParameter] Task<AuthenticationState>?` | Resolves `TenantId` (existing) and, new for this section, `PlatformActorId` — the acting host, attributed on both `IssueTelegramGroupLinkCodeCommand` and `RevokeTelegramAnnouncementChannelCommand`. |

## Composition

- **Composes:** `FlowLineField` (bot token), `FlowButton` (Connect/Disconnect/Generate code), `AssistRow` (each channel row), a native `<dialog>` (Revoke confirmation) — no new shared component introduced; the dialog is local markup + a generalised two-function JS helper (`wwwroot/js/dialog.js`), not a new `Flow*` primitive, since this is its only call site today (extract to a shared component if a second one appears).
- **Composed by:** the §4a settings shell (the «Telegram» drum cell), and the `/admin/settings/telegram` deep-link fallback page.

## Discrepancies / backlog

- **Loading vs not-connected ambiguity in the Connect section** — see §2 above. Pre-existing (flagged in the page spec before this issue), not fixed here; scope is the new section only.
- **Revocation history is not shown.** `ListTelegramAnnouncementChannelsQuery` returns revoked channels too; this section filters them out client-side. A future audit view could surface them — no issue filed yet, noting the gap rather than silently discarding query data the UI could use.

## The row «Telegram-бот» of «Канали простору» — boards `IntegrationsTelegram*` (#8318, layer 2)

The body is one row of the block «Канали простору» of the category «Інтеграції» (board `Integrations`), not flat sections with inline buttons.

- **Off:** «Telegram-бот · токен від @BotFather» and the pill «Підключити», which opens the sheet «Підключити Telegram-бота»: the hint, the field «Токен бота», the line «Як отримати токен ›» (three steps in the same sheet, key «Готово» back to the field), one round key «Підключити» — dead until a token is typed (the live per-keystroke value counts, #5574).
- **On:** «підключено · @username ›» opens the bot's sheet: the username, the state in words («працює» / «не доходять повідомлення»), «Канали · N» with «Відкликати» (one confirmation sheet), «+ Додати канал» (the step «Згенерувати код» → the command to paste into the group and «Копіювати») and the rose «Відключити бота» (one confirmation sheet saying «Учні перестануть отримувати повідомлення в Telegram»). The webhook URL is technical and shown only when the bot is broken, behind a folded line «Деталі для підтримки ›».
- Each sheet's one round key lives on the dock (it takes the dock over the page's keys and gives it back). From 768 px the shared dock is not drawn, so the token sheet and its «Як отримати токен» step, like the bot's sheet, draw the same key as the foot of their own panel (`FlowPanelActions`; boards `DeskIntegrationsTelegramToken`, `DeskIntegrationsTelegramHow`; #12732). Nothing the body did before is removed: connect, disconnect, the code, the list and revoke all remain.
- Not yet shown: the time of the last error («остання помилка 10:42» on `IntegrationsTelegramOnError`) — the status carries none; it needs the status to record it.
