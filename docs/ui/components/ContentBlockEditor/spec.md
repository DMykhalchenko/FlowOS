# ContentBlockEditor — spec

| field | value |
|---|---|
| **Type** | `ContentBlockEditor` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/ContentBlockEditor.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 · §4a |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

The **ContentHub block editor** — an ordered list of content blocks (text / gallery / …) the author reorders and edits. Into the practitioner/admin ContentHub create/edit pages.

## API
| Parameter | Type | Purpose |
|---|---|---|
| `Blocks` | list<ContentBlockEditorItem> | Ordered blocks. |
| `Disabled` | bool | Read-only. |

## Behaviour
- Blocks stack as tonal line-rows (not cards); each: reorder up/down, remove, edit body. Text blocks use the `FlowTextarea` line-field (#2202); the block-type and heading-level pickers are the `FlowSelect` §2 select (#2831).

## Discrepancies / backlog
- ~~Raw `<select>` for block-type and heading-level → the **FlowSelect** §2 select.~~ **RESOLVED (#2831)** — both are `<FlowSelect>` now (`ContentBlockEditor.razor`), each with a visible §2 label (FlowSelect has no aria-label passthrough, so the label is its accessible name); heading level binds the `int` through a `HeadingLevelText` string proxy. No raw `<select>` remains.
- ~~Raw `↑ ↓ ✕` glyphs → route through **FlowIcon**.~~ Done (#2226): reorder/remove use `chevron-up` / `chevron-down` / `remove`; add controls use the `add` icon.
- ~~Raw `<textarea class="flow-input">` → the **FlowTextarea gap** (add a multiline line-field). (#1882)~~ **RESOLVED (#2202)** — the text block now renders `<FlowTextarea>` (`ContentBlockEditor.razor:47`); no raw `<textarea>` remains (canon-rot sweep #2460).
- ~~hardcoded strings → localise EN+UK.~~ Done (#2226): all field labels/placeholders under `ContentBlockEditor.*`; type-select options reuse `ContentBlock.*`.
