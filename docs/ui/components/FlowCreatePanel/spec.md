# FlowCreatePanel — spec

| field | value |
|---|---|
| **Type** | `FlowCreatePanel` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowCreatePanel.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — editing surface |
| **Vocabulary** | *(form shell)* |
| **Board** | `canvas/EventForm.html`, `canvas/DeskWizard.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

The **create/edit shell** — ONE ratified form pattern (smith 2026-07-07) for every create/edit surface reached from the create-menu (§6b) or an edit affordance. Header → **flat line-field body** → **bottom action dock**. Supersedes the drum/Guide editing-surface (§4a); no bordered form card, no centred ≤640px column, no `form-actions` row.

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Title` | `string` | Header title (serif). |
| `Subtitle` | `string?` | One-line subtitle under the title. |
| `ContextBadge` | `RenderFragment?` | The `.ctxbadge` (з календаря · <date> / з CRM · <name>) beside the subtitle when the form is context-prefilled. |
| `Role` | `string?` | Role label in the header (Практик / Хост). |
| `ChildContent` | `RenderFragment` | The flat line-field body (`FlowForm` / `FlowLineField` rows + optional Учасники section). |
| `Actions` | `RenderFragment` | Bottom action-dock keys (Скасувати · Створити / Зберегти; Edit adds the danger «Скасувати подію»). |
| `OnSaveAsDraft` / `SaveAsDraftLabel` | `Func<Task>?` / `string?` | **#5606** — an optional THIRD dock key ("Чернетка" or the caller's label), rendered between Cancel/Delete and the confirm key, ghost weight (`DockKeyKind.Default` — the same "secondary, not primary/danger" treatment `RentChargeDetail`/`HostLeaseDetail` already use elsewhere). Absent when not passed — every other consumer's 2-key dock is unchanged. Create-slot passes it create-mode only. |
| `TitleEditable` / `OnTitleChanged` | `bool` / `EventCallback<string?>` | **#5606** — when `true` AND `Title` is non-empty, the header title renders a trailing pencil (`FlowIcon "edit"`, `.flow-btn-link` — an inline link, no bordered chrome) that swaps the `<h1>` for an inline text input; Enter/blur commits and invokes `OnTitleChanged` with the edited text, Escape reverts with no emission. **The pencil is an affordance on an existing name, not a standing control** (owner review 2026-09-14) — it renders only once there is something to edit, never beside empty/whitespace text. Lets a page fold its own separate "name" line-field into the header itself instead of standing again in the body. Default `false` — every other consumer keeps the plain, non-interactive `<h1>` unchanged. |

## Behaviour

- **Header** — watermark + role · title (serif ~23–24px) · subtitle (`--sumi-3`), with an optional context badge.
- **Flat line-fields** (lines not boxes, §0) — each field is `label (10px uppercase, --sumi-3) · value (15–16px) · hairline underline (--line-1)`. Paired numerics use a **two-up row** split by a vertical hairline (Початок/Кінець, Місткість/Ціна, …). Discipline fields prefix the element colour dot.
- **Bottom action dock** (auth-dock parity, §4) — equal-width keys, blurred `--dock`, radius 16, hairline slits; each key = icon + label stacked, confirm take-coloured. **Never a full-width button.** Create = `Скасувати · Створити`; Edit = `Скасувати подію` (`--ouchre` danger) `· Зберегти`. **A third, secondary key (`OnSaveAsDraft`) may sit between Cancel/Delete and the confirm key** (#5606) when a create surface offers a non-primary save variant; absent by default.
- **Учасники section** — every create form can add учні/клієнти during creation: «Учасники · N» label, participant rows (34px element-tinted avatar · name · type/detail · remove ×), then a take-outlined «Додати учня / клієнта» add-row.
- **Context-prefill** — from the calendar → Дата prefilled, highlighted (`--take-lo` + ✓) with a «з календаря» badge; from CRM → the client prefilled in Учасники with a «з CRM» badge, date left to pick.
- **Primitives** — segmented toggle (`.seg`/`.o.on`) for binary choices; chips (`.chip`/`.chip.on`) for multi-select; the two-up numeric row. All from §2 / §4a.
- **Validation** inline per-field (`--ouchre`); a consequential edit surfaces an «N учнів записані — зміна сповістить» hint / confirmation bottom-sheet, never a silent accept.
- **The dock re-syncs when the confirm key's LABEL changes, not only its enabled state (#4338).** The panel keeps the dock in step by comparing what it last published; `SaveLabel` was missing from that comparison, so a form whose key is computed — the schedule import's «Розпізнати» → «Створити 12» → «Створити 13» — kept whatever label it entered with, and the key silently understated what pressing it would do. A static label (every other consumer today) is unaffected: the comparison simply never fires.

## Composition

- **Composes:** `FlowForm` (flat body layout), `FlowLineField` rows, `FlowSegmented`, chips, the Учасники participant rows, `FlowDock` (action dock).
- **Composed by:** every create/edit surface — event/class, client (CRM), membership, product, add-teacher, payment, collaboration, studio/hall.

## Discrepancies / backlog

- Per-form field sets (event · client · membership · product) are enumerated in §4a; add-teacher / payment / collaboration / studio-hall reuse the same shell without a bespoke field list.
- Settings and the onboarding-gate still navigate by category (former drum) — the **form body inside** each category now follows this flat line-field pattern; reconcile the settings navigation surface separately. (#1885)
