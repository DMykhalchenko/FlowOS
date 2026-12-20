# AuthDock — spec (folded)

Board: `canvas/SignInCode.html`, `canvas/SignInMore.html`, `canvas/DeskSignIn.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `AuthDock` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/AuthDock.razor` |
| **Status** | **folded** → see [`FlowPlate`](../FlowPlate/spec.md) |

A FlowPlate of .adk keys — the auth key row.

This component is **not a separate blueprint** — its behaviour is documented under **[FlowPlate](../FlowPlate/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

**Not used on `/account/sign-in` since DEC-158 (#6913).** That page's confirm control is an in-flow button under the last field (see [`sign-in/spec.md`](../../pages/account/sign-in/spec.md)); the dock stays on the other auth pages until their own slices.
