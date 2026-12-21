# AccessSettingsBody — spec («Доступи», #7446)

Boards (via `docs/ui/redesign/board-index.md`): phone `Access`, `AccessSheet`, `AccessEmpty`, `AccessAdmin`, `AccessInvite`, `AccessInviteNotFound`, `AccessInviteBusy`, `AccessRemove`, `AccessSheetInvited`; 1440 px `DeskAccess`, `DeskAccessInvite`, `DeskAccessEmpty`; the row that leads to it: `SettingsPlaceSpace`, `DeskSettingsPlaceSpace` (docs PRs #10338, #10339). Decisions: DEC-257 (D23-K2), DEC-279 (D27-A1); backend: #7435 (`SpaceMember`, `InviteSpaceAdministrator`, `RemoveSpaceAdministrator`, policy `space.owner`).

| field | value |
|---|---|
| **Type** | settings category body (`SettingsTree.SpaceAccess` = `space-access`, section «Простір») |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/Settings/AccessSettingsBody.razor` (+ `AccessInviteSheet`, `AccessMemberSheet`) |
| **Reached by** | `/settings?place=space` → row «Доступи» (between «Сповіщення учням» and «Тариф і рахунки»); `/settings?active=space-access` |
| **Data** | `ISpaceAccessClient` (`GetAsync`, `InviteAsync`, `RemoveAsync`), each call from its own child scope (ADR-0014) |
| **Visible to** | the owner and the administrators of the space (the Host role) |

## What it shows

- **Власник** — the owner, with «ви · усе, зокрема тариф і оплата» for the owner, «власник простору» for an administrator.
- **Адміністратори** — each administrator: name, «пише від простору · з <дата>» (the date is `SpaceMember.JoinedAtUtc`; «ви ·» in front of the viewer's own row), or «запрошення надіслано» with the state «чекає» for an invitation not yet accepted. With none: «Крім вас, простором не керує ніхто.»
- **«+ Додати адміністратора»** under them (the owner only).
- The dashed card **«Лише власник»** — «тариф і рахунки · провайдери оплати · видалити простір» — for both: it marks what an administrator cannot reach.

## Who changes what

- **The owner** sees the list and changes it: rows open a card, «+ Додати адміністратора» opens the invite card.
- **An administrator** sees the list **read-only** (board `AccessAdmin`): no «+ Додати», rows are not buttons, the line «Список змінює власник.» stands under the administrators.
- The refusals are the server's (policy `space.owner`, `space.owner_only`), not the markup's: hiding the controls is the board, enforcing is #7435.

## Cards (the detail of the page's one FlowMasterDetail — a panel from 768 px, a sheet below it)

- **Invite** («Додати адміністратора»): one field, the e-mail of the person's FlowOS account, and the foot key «Надіслати запрошення». The server's refusals show under the field: no account with that e-mail (`AccessInviteNotFound`), the person already runs a space of their own (`AccessInviteBusy`), already an administrator, already invited. Success closes the card and reloads the list.
- **Administrator**: «Може» (four lines) and «Не може: …», the foot key «Забрати доступ». It asks once — the card becomes the question «Забрати доступ <імʼя>?» with three facts (messages stay under the author's name; classes, students and history stay; the entry closes) — and the same key answers it. The owner cannot be removed.
- **Invited person**: «Запрошення надіслано · чекає» and the key «Скасувати запрошення» (no question: nothing to lose yet).

## Notes

- The foot keys are the `LeaderDetailFrame` mechanism of «Ведучі» (#9483): a key in the panel's foot from 768 px, the dock's key below it. The phone boards draw the same action as a text row; the key is what the owner ruled for every card (#9483).
- A key that asks and then acts is ONE handler (`AccessMemberSheet.PressAsync`): the frame re-hands the dock a key only when its label or enabled state changes, and the question and its answer share the label «Забрати доступ».
- **Not here:** where the invited person **accepts** the invitation (`AcceptSpaceInvitation` exists; no screen or notification shows it to the invitee — an open question to the owner), and hiding «Оплата» and «Тариф і рахунки» from an administrator's place list (no board draws that list).
