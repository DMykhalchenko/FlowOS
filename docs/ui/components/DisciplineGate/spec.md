# DisciplineGate — spec

| field | value |
|---|---|
| **Type** | `DisciplineGate` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DisciplineGate.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §gate · [`../../component-canon.md`](../../component-canon.md) §4a |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done · **student first-run gate removed 2026-11-04 (owner, #6959)** — this component serves the teacher and space gates only |

The canonical **settings surface for choosing disciplines** — the **§4a editing surface** specialised: a **category drum** (Disciplines active, siblings locked) + search + `DisciplineMultiSelect` (Inline mode, FlowOS#4104) + the shared **contextual dock** (Close · Довідка · Save). One implementation for Student / Practitioner / Admin. The drum's own toolbar owns search (`EnableSearch="false"` on the child, to avoid a duplicate).

## API
| Parameter | Type | Purpose |
|---|---|---|
| `Entries`·`Selected`·`OnToggle`·`OnToggleAll` | taxonomy/set/cb/cb | Discipline data + toggle-one + select-all, forwarded to `DisciplineMultiSelect`. |
| `OnSave`·`SaveLabel` | Func/string | Save = dock lit key (accent C). |
| `CloseTarget` | string | Close destination. |
| `HardGate` | bool | Onboarding gate — Close disabled until satisfied (dock lock, §4a). |
| `Error` | string? | Inline error. |
| `MaxSelected` | int? | FlowOS#5318 — forwarded to `DisciplineMultiSelect`. `null` (default) since this gate's one live consumer (student) is personal selection either way; kept nullable rather than hardcoded because the component's own canon allows an unbounded (studio/admin) consumer. |

## Behaviour (§4a)
- Drum on top (Disciplines active, siblings locked with lock glyph) · body = search + `DisciplineMultiSelect` · contextual dock Close/Довідка/Save (Save = take accent C). Hard-gate → Close disabled, dock lock-dimmed.
- **The locked siblings are the ACTUAL neighbours of Disciplines in the settings category list — «Безпека» left, «Платежі» right** (#3008). The drum's whole job is to say *where you are standing* among the settings; a sibling that is not in that list tells the newcomer the app has a room it does not have. Before #3008 the component defaulted to «Вигляд» and «Роль і студії»: the second had been retired in #2890/#2891 (facet activation moved to the header account menu) and named a category that no longer existed anywhere, and the first was a real category that is simply not adjacent. This mockup was wrong too — it drew «Профіль», which is not a settings category at all, so implementing it literally would have reproduced the same defect from the canon side. When the settings list changes, this drum changes with it.

## Composition
- **Composes:** category drum (`FlowRing`), `DisciplineMultiSelect`, `FlowDock`. **Composed by:** onboarding gate, `/me`+`/practitioner/settings/disciplines`, admin.

## Discrepancies / backlog
- **Only the student surface still hosts a standalone gate** *(narrowed, canon-rot sweep #2460)*. The unified-settings fold (#1890) has largely landed: `/practitioner/settings/disciplines` is now a **redirect**, and admin hosts the disciplines **body inline** as a settings category. What remains: `Components/Pages/Student/DisciplinesSettingsPage.razor:26` still mounts the standalone `DisciplineGate` with its **own drum and own dock**, so the student path is a second editing surface. Fold it into the unified settings drum. (#1890)
