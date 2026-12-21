# ClassPlaceDetail — component spec

| field | value |
|---|---|
| **Component** | `src/Web/FlowOS.Web.UI/Components/Shared/ClassPlaceDetail.razor` |
| **Used by** | `FeedPage` («Актуальне»), opened from the row of the item «Додайте адресу заняття» ([`NeedsActionBlock`](../NeedsActionBlock/spec.md)) |
| **Boards** | `canvas/ActionClassPlace.html` (phone), `canvas/DeskActionClassPlace.html` (1440), the row on `canvas/ActualClassPlace.html` — via [`board-index.md`](../../redesign/board-index.md) |
| **Issue** | #8950 (INV-SCH-020, `Release.Scheduling.ClassPlaceItem`) |

## What it is

The detail that asks the practitioner for the address of a class of their own that has no studio and no place. A detail of the feed's `FlowMasterDetail` (the slot `<Detail>`, like `EventDetail`): a bottom sheet on the phone, the panel on the right from 768 with its keys at the foot of the panel (`FlowPanelActions`). It is **not** a `FlowSheet` of its own. Top to bottom:

1. the title **«Адреса заняття»** and under it the class's own name;
2. one hairline fact row **«Заняття · <день, дата> · <початок>–<кінець>»**;
3. one plain sentence: «Очне заняття без студії потребує адреси: за нею люди знаходять місце.»;
4. one line field **«Адреса або орієнтир»** (`FlowLineField`) with the map pin as its trailing action (`AddressMapPicker`, `IconOnly`) — the same line the wizard's «Інше місце» has;
5. the reason one line above the dock, in words (D41), while «Зберегти» is not pressable: **«Вкажіть адресу»**.

The dock is **«Закрити · Зберегти»**. «Зберегти» is enabled once there is an address **or** a picked point (the aggregate wants one of them, never neither); it gives the class its place through `SlotPlaceClient.SetPlaceAsync` → `SetSlotPlaceCommand` and reports it to the page, which takes the row off its list (the item itself closes through the outbox a moment later). «Закрити» leaves the item open and saves nothing. A refusal of the domain (the class was cancelled meanwhile, it now has a studio) is shown as a line in the sheet and the sheet stays.

## Parameters

| Parameter | Type | Meaning |
|---|---|---|
| `Actor` | `PlatformActorId` | the practitioner, who owns the class |
| `SlotId` | `Guid` | the class |
| `Title` | `string?` | the class's own name |
| `StartUtc` / `EndUtc` | `DateTimeOffset?` | the class's time (the item's `ClassStartsAtUtc` and `DeadlineUtc`) |
| `OnClose` | `EventCallback` | «Закрити» (the page clears its selection) |
| `OnSaved` | `EventCallback` | the place was saved |

**Composes:** `FlowLineField`, `AddressMapPicker`. **Composed by:** `FeedPage`.

**нет доски:** a filled state and an error state of the sheet (they follow from the rules above), and a dark variant (the source boards have none).
