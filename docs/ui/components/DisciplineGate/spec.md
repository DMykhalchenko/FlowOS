# DisciplineGate — spec

| field | value |
|---|---|
| **Type** | `DisciplineGate` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DisciplineGate.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §gate · [`../../component-canon.md`](../../component-canon.md) §4a |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

The canonical **settings surface for choosing disciplines** — the **§4a editing surface** specialised: a **category drum** (Disciplines active, siblings locked) + search + canon chips + the shared **contextual dock** (Close · Guide · Save). One implementation for Student / Practitioner / Admin.

## API
| Parameter | Type | Purpose |
|---|---|---|
| `Entries`·`Selected`·`OnToggle` | taxonomy/set/cb | Chips data + toggle. |
| `OnSave`·`SaveLabel` | Func/string | Save = dock lit key (accent C). |
| `CloseTarget` | string | Close destination. |
| `HardGate` | bool | Onboarding gate — Close disabled until satisfied (dock lock, §4a). |
| `Error` | string? | Inline error. |

## Behaviour (§4a)
- Drum on top (Disciplines active, siblings locked with lock glyph) · body = search + `DisciplineChips` · contextual dock Close/Guide/Save (Save = take accent C). Hard-gate → Close disabled, dock lock-dimmed.

## Composition
- **Composes:** category drum (`FlowRing`), `DisciplineChips`, `FlowDock`. **Composed by:** onboarding gate, `/me`+`/practitioner/settings/disciplines`, admin.

## Discrepancies / backlog
- One editing-surface with unified-settings (#1890) — disciplines as a category. (#1890)
