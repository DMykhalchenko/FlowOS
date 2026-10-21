# SpaceDetail — spec

| field | value |
|---|---|
| **Type** | `SpaceDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SpaceDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · [`StudentDetail`](../StudentDetail/spec.md) · **SpaceDetail** · [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) |
| **Vocabulary** | FeedItem (expanded) — unclaimed-slot kind |
| **Board** | `canvas/SpacePublic.html`, `canvas/DeskSpacePublic.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done — shipped (#2429, the second slice of #2416; canon written #2441) |

The **expanded view of one unclaimed open slot** — the drill-in of Стрічка's «Простори» cell (`pages/me/feed`, teacher facet): classes a collaborating studio has scheduled with **no instructor assigned**, which this practitioner may claim. Before #2429 the group rendered hand-rolled `fd-sp-*` cards with an inline «Зайняти» button; folding it onto the standard row law made the claim a **dock action on an item-open sheet**.

FOCUS = **the class** — an unclaimed slot has no teacher yet, so `EventDetail`'s "no named teacher → the class title is the focus" fallback is this sheet's *normal* case.

## Why not `EventDetail`

Deliberate: the slot is a real `ScheduleSlot` with a real id, so reusing the booking detail would have been mechanically possible — and wrong. `EventDetail`'s dock offers **«Записатися»**, and putting a *book-this-class* key in front of the practitioner who is being asked to **teach** it inverts the relationship. An unclaimed slot has no booking next-move for its own prospective teacher; it has exactly one: claim it.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Slot` | `FeedEventItemDto` | — | **EditorRequired.** The full feed row. No fetch: everything shown is already loaded, and the claim call needs only the row's own `SlotId` + `StudioTenantId`. |
| `OnClaimed` | `EventCallback` | no-op | Raised after a **successful** claim; the feed drops the slot (it is no longer unclaimed) and clears its selection. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

Actions are **not** parameters — they morph the nav-dock via `ShellDockState`. The **claim call lives in this component** (`IPractitionerScheduleClient.ClaimSlotAsync`), not the feed: the sheet owns the busy/error state its dock key reads, and the feed only reacts to the outcome.

## Content

- **Hero** — studio name as the ctx eyebrow; the **class title as the serif focus**; sub-line = «Викладача не призначено» (`Spaces.Unclaimed`) — the fact that makes this slot claimable.
- **Rows** — date + time range (`schedule` icon); hall (`room` icon, omitted when the slot has none). No capacity meter and no booking state: neither is a fact the claiming teacher acts on.
- **Error** — a localized domain error under the rows (`flow-inline-message-error`) when a claim is refused.

## States

There is no loading or error *load* state — the item is fully known from the feed row (family law, §6b).

| State | Dock |
|---|---|
| Idle | «Назад» + **«Зайняти»** (`check`, primary) |
| Claim in flight | «Назад» + «Зайняти» **disabled** |
| Claim refused (e.g. someone claimed it first, or the practitioner is unavailable at that time — never the reason why, per epic #4431 AC4) | «Назад» + «Зайняти» **re-enabled**; the localized error shows in the sheet, the row stays in the drum |
| Claim succeeded | — the sheet closes and the slot leaves the feed in place |
| No `StudioTenantId` / no signed-in actor | «Назад» only (nothing to claim against) |

## Behaviour notes

- **The claim next-move is threaded through a concrete-type field** (`FeedEventItemDto.StudioTenantId`, read via an `is FeedEventItemDto` cast) rather than a formal `IFeedItem` next-move member. That contract gap is real and pending ADR-level work — see `pages/me/feed/spec.md` → Discrepancies. #2429 folded the *rendering* onto the shared vocabulary without inventing the missing abstraction.
- The group is sourced by `SpacesFeedSource`, aggregating `GetUnclaimedOpenSlotsQuery` per active collaboration, guarded per tenant so one studio's failure does not blank the rest.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721). The hero is the studio (ctx) and the class (title); «Викладача не призначено» was the hero's sub-line and is now the sheet's one **wait** badge.

- **Facts** are labelled rows: «Дата», «Час» (start–end) and «Місце» (only when the slot has a location). The leading icons are gone — a row has a label or an icon, never both.
- No action row exists on this sheet, so there is nothing to carry an icon.

