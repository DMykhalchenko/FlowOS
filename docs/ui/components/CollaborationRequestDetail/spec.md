# CollaborationRequestDetail — spec

| field | value |
|---|---|
| **Type** | `CollaborationRequestDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CollaborationRequestDetail.razor` (new — #5655) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) · [`RentChargeDetail`](../RentChargeDetail/spec.md) · [`HostLeaseDetail`](../HostLeaseDetail/spec.md) · **CollaborationRequestDetail** |
| **Vocabulary** | FeedItem (expanded) — **collaboration-request** kind, `CollaborationRequestFeedItem` |
| **Board** | `canvas/SpacePropose.html`, `canvas/LeaderSheet.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-first (#5655, split out of #5609) |

The **expanded view of one collaboration request this practitioner has sent to a studio and nobody has answered yet** — the drill-in of a row in the teacher facet's «Запити» cell (`pages/me/feed`). The mirror of `HostLeaseDetail` from the other side of the same question: there a studio offers its hall, here a practitioner asks for space.

FOCUS = **which studio, and since when it has been waiting** — the studio's name is the focus, the date the request was sent is the sub-line. Not an amount and not a window: nothing has been agreed yet, so there are no terms to show. The only thing this sheet has to say is *who has not replied, and for how long*.

## Why this is not `HostLeaseDetail` and not a status line on the find-space tile

Different aggregate (`Practitioner.StudioCollaboration`, not `Leasing.HostLease`), different direction (asked, not offered), and — the §6b family test — a different next-move: withdraw only, never end, never accept. And it is not the tile: the find-space tile answers «чи я вже просив цю студію» while standing in a search result, one studio at a time. A request in flight is a thing the practitioner is waiting on, which is a feed row, not a property of a search result (#5655).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Request` | `CollaborationRequestFeedItem` | — | **EditorRequired.** The full feed row (collaboration id, studio name, sent date); no fetch. |
| `OnResolved` | `EventCallback<CollaborationDto>` | no-op | Raised after a **successful** withdraw, carrying the state the sheet **read back** — never one the caller infers. The cell drops the row: a withdrawn request is no longer open, and this cell holds only open ones. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

Actions morph the nav-dock via `ShellDockState`, like every §6b sibling — no per-detail button row.

## Content

- **Hero** — the studio's name as the focus, the localized state word («очікує відповіді») as the ctx eyebrow, «Запит надіслано <дата>» as the sub-line. The studio name is joined by the client (`GetOwnCollaborationsAsync`), never a tenant guid; an unresolvable one falls back to a generic localized label, the same rule the sibling sheets use for an unresolvable party.
- **Note** — one fixed line saying what withdrawing does and does not do: the studio stops seeing the request, and nothing else changes, because nothing was agreed. Said here, at the moment of the decision, for the same reason `HostLeaseDetail` states its own end-consequence there.
- **Error** — a localized domain error under the body (`flow-inline-message-error`) when the transition is refused; the dock re-enables.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721). The hero is the studio alone; the state eyebrow and the «Запит надіслано …» sub-line left it.

- **The state is ONE badge**, «Очікує відповіді» (**wait**) — the feed row's lowercase word, capitalised because it now stands alone.
- **The send date is a labelled fact**, **Надіслано** (a bare date on the studio's clock, #3058).
- The withdraw note is prose, unchanged.

## Dock

| State | The dock offers |
|---|---|
| **Invited**, sent by this practitioner | «Назад» + **«Скасувати пропозицію»** (primary — `Withdraw` takes no argument, so one tap is the whole act) |
| a transition is in flight | the acting key disables; «Назад» stays |

### Why there is exactly one key

Asked of the aggregate, not assumed. `StudioCollaboration.Withdraw` requires the caller to be the request's own initiator (`RequireInitiator`, DEC-129) and refuses anything but `Invited` — and every row that reaches this sheet is both, because the cell's source selects on exactly those two facts. **«Прийняти»/«Відхилити» are absent**: the studio answers a request, never its sender, so offering either here would be offered-then-refused — §6b's named failure.

## What this sheet deliberately does not offer

- **No re-send and no edit.** A request carries no terms to edit, and re-asking after a withdrawal is the find-space act again, from the search surface where the studio can be looked at first (#5609 item 1).
- **No studio page link.** Deliberately deferred, not forgotten: `CollaborationDto` carries `TenantSlug` and the link would be one line, but a detail sheet that navigates away mid-decision is a different shape from the sibling sheets, none of which leave. If the owner wants it, it is a dock key on this sheet, not a link in the body — filed as a question rather than invented here.
