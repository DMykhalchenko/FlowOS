# FlowPanelActions — spec

> **#7320, layer 6/6 (board `TabletSplit`, D52-L6, merged with #8907; Danylo, team chat 28.10).** On 768–1023 px a detail panel stands beside its list, and the keys of the open detail are a glass bar at the foot of that panel, not a dock centred under both.

| field | value |
|---|---|
| **Type** | `FlowPanelActions` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowPanelActions.razor` (+ `.razor.css`), mounted by `FlowMasterDetail` inside its detail pane when `Sheet` is true |
| **Board** | `canvas/TabletSplit.html` — the bar inside the panel («Пауза · Змінити · Відмітити всіх»); via [`board-index.md`](../../redesign/board-index.md) |
| **Reads** | `ShellDockState.Current.Keys` — the keys the open detail already handed to the dock (`DockContext.Keys`, `DockKey`) |

## Behaviour

- **From 768 to 1023 px**, while a detail sheet is open and its context carries `Keys`: a bar of equal keys at the foot of the pane — 60 px high, radius 20, 20 px from the sides and the bottom, the keys separated by hairlines; the key of kind `Primary` is the lit one (the take tone, bolder), `Danger` reads ouchre, the rest are quiet. Labels only, as the board draws them.
- **The dock is not drawn in that band while the bar is** (`app.css`: `body:has(.fpa)` hides the contextual dock and its fade). The bar is the dock's keys moved, not a second set: one click handler, one `Enabled`.
- **Sticky at the pane's foot.** The pane is a column in this band, so the bar sits at the bottom of a short detail and stays under a long one while the detail scrolls under it; the pane's dock reserve is dropped.
- **A detail draws no bar of its own.** The mechanism is general; `ClientDetail` (#8286) keeps its foot block from 1024 px (`DockContext.HiddenOnDesktop`), and below 1024 it hands its keys here like any detail.
- **Not drawn** below 768 (a sheet — the dock carries the keys), from 1024 (the surface that wants a bar draws its own), and for a context without `Keys`: the Close · Guide · Save triple of an editor is not a panel's action and stays in the dock.
- Nothing is kept: the bar reads the dock state on every change and draws nothing when the context is gone.
- **«Готово» that only closes the sheet is not drawn** (`DockRoles.Done`, #13924, boards `DeskMyPlanLevels` / `DeskMyPlanHours`): the panel's ✕ does it. The phone's dock keeps the key; a bar that held nothing else is not shown.

- **The foot of a create/edit form or wizard, from 1024 px (#9636, D52-K1, boards `DeskEditOverview` / `DeskRentRequest` / `DeskWizard`):** the keys sit on the EDGES of the form column — back/cancel (the first key) at the left edge, the main key (the last) at the right edge, a secondary key between them — not on equal cells centred in it (`app.css`, `.flow-create-view > .fpa`). The CIRCLES stand on the column's edges, not 24 px inside them: the foot drops the panel's side padding there and the first and last key align their circle and label to the edge (#9665, layer 1; D52-M2). Below 1024 the foot keeps its equal cells (768–1023) and the dock.
- **The foot of a `FlowSheet` that gives its keys to the dock (`Dock.EnterOver`, #11653, #11660):** the sheet draws `<FlowPanelActions />` as its last child, because from 768 px the shared dock is not drawn. In the side panel (from 1024 px) the foot is the panel's last row, pinned to its bottom edge (`FlowSheetPanel.razor.css`); in a dialog (768–1023 px, and a `Centered` sheet) it is sticky at the dialog's bottom edge, the hairline runs edge to edge, so a dialog that scrolls inside itself keeps its key in reach. The foot of the page behind a sheet that draws its own stays under the scrim (`app.css`). A sheet that opens a popover instead of a dialog from 1024 px (`EventWizardChoiceSheet`) has no sheet, and no foot, there. `SheetPanelFootGuardTests` holds the list of sheets with no foot to those shown not to need one; it is empty.


## Accessibility

`role="toolbar"` named «Дії»; the keys are buttons, a permanently disabled one keeps its `title`; the focus ring is the control ring inside the key (D41-F1).

## Not here

Settings (`FlowMasterDetail` without `Sheet`: its detail is always open and its context is the editor triple), the calendar's own day panel keys beyond what its detail hands to the dock.
