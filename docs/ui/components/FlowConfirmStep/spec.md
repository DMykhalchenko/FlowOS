# FlowConfirmStep — the confirmation as a step of the same sheet (D41-F6a / D41-F6b) — spec

| field | value |
|---|---|
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowConfirmStep.razor` · `wwwroot/js/confirm-step.js` · `FlowNotices` (announcement and toast) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §18 · D41-F6a, D41-F6b, D41-L1 ([`../../redesign/decisions-D41-states-focus-a11y.md`](../../redesign/decisions-D41-states-focus-a11y.md)) · D41-V3 (a sheet over a sheet is not opened) |
| **Mockup** | the owner's canvas v148, boards **W1-M2-04** «Скасувати заняття?» and **W25-03** (no separate `mockup.html`: a parallel mockup is how a canon drifts) |
| **Status** | spec-first (#7752). The component is built; **no page uses it yet** — each of the 13 places moves in the PR that rewrites its page (D44-R3, stage by the row of `Baselines/dock-danger-keys.txt`), and removes its line from the ratchet there |

## When a step, when a toast (D41-F6b)

A **step** if the action is irreversible, touches money, or touches other people. Otherwise the action runs **at once** and a toast **«Скасувати»** gives the state back **fully** (the place in the queue, the position in the list included). If it cannot be given back fully, it is a step. The page's rewrite PR makes the classification and writes it in one line of its description.

## The step (D41-F6a)

The content of the **same** sheet or panel is replaced — a sheet over a sheet is not opened (D41-V3). The dock becomes two keys:

| key | what it is |
|---|---|
| **«Назад»** | outlined (`DockKeyKind.Default`), `Role = back` |
| **the destructive key** | `DockKeyKind.Danger`, **verb and object** («Скасувати заняття»), `Role = confirm`; **unavailable** until the required step is done, and the reason is written in words beside the step (S4) — never only a grey key |

The body, in this order: the **question** («Скасувати заняття?») · **what / when / where** · **the consequences in words** (who is notified, what happens to money — by the rules of the space) · the **required step**, if there is one (a reason).

### Focus

| moment | where the focus goes |
|---|---|
| entering the step | the **first element of the required step**; no required step → **«Назад»**. **Never the destructive key**: Enter does not press it, only an explicit Tab then Enter or Space |
| «Назад» or Esc | back to the previous content of the sheet; the focus goes to **the key that opened the step** (the page marks it `Role = confirm-opener`) |
| after a refusal (`OnConfirm` returned `false`) | **stays on the destructive key**: it is not disabled while the action runs (a disabled button drops the focus to the document); a second press is refused by the component. The page's error is a `role="alert"` line on the step |
| after success | the sheet or panel closes; the focus goes to the row that opened it **if it stayed in the list** (for example with the status «скасовано»), else the **next** row, else the **previous**, else the **heading of the list** (a single screen: the page `h1`) — a general rule of `panel-focus.js`, not a page one |

Esc is heard **while the step is up, wherever the focus is** (the dock is outside the sheet), and it does not close the sheet — it goes back one step.

### After success

A **polite** announcement «<що> скасовано» (the page passes the sentence in its language), through `FlowNotices` — one `role="status"` region for the whole shell. The component calls it only when the action reports that it was done: `OnConfirm` returns `true` for done, `false` when the page showed an error and the step must stay.

## The toast «Скасувати» (D41-L1)

`role="status"` — the region is in the page empty and the toast is put INTO it (a region inserted together with its text is often not read) — **at most 10 s** with an action. One at a time: a new one replaces the old. It sits above the dock. The timer **stops while the toast is hovered or holds the focus** — a keyboard user cannot reach a ten-second control in time otherwise. The action runs the page's `undo`; if it throws, the toast says so (`Common.UnexpectedError`) and the state is not claimed restored.

## Contract

| parameter | |
|---|---|
| `Question` | required |
| `Facts` | `RenderFragment` — what, when, where |
| `Consequences` | `RenderFragment` — in words |
| `RequiredStep` + `RequiredDone` + `RequiredHint` | the slot, whether it is done, and why the key is unavailable (words) |
| `ConfirmLabel`, `ConfirmIcon` | the destructive key |
| `DoneAnnouncement` | the sentence announced after success |
| `OnConfirm` | `Func<Task<bool>>` |
| `OnBack` | `EventCallback` — «Назад» and Esc |
| `Notice` | an error line (`role="alert"`) the page owns |

The component enters the dock itself and gives it back through the token (`ShellDockState.Exit`), so a page that re-enters its own dock when the step closes is not clobbered.

## Enforcement

`DockDangerKeyRatchetGuardTests` — `DockKeyKind.Danger` outside `FlowConfirmStep.razor` only at the places of the baseline, which may only shrink. Component tests: the focus on entry with and without a required step; Enter on entry confirms nothing; the destructive key unavailable until the step is done and the hint in the markup; «Назад» and Esc; the announcement only after `true`.

**Open for the owner:** the toast sits last in the document, so a keyboard user reaches «Скасувати» only after the rest of the page; the clock stops on focus but nothing brings the focus there. Options: a shortcut, or the toast placed right after the opener's region. Not decided here — no page raises a toast yet.
