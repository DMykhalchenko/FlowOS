# FlowEntityPicker&lt;T&gt; — spec (consolidation target)

| field | value |
|---|---|
| **Type** | `FlowEntityPicker<T>` *(new — generic)* |
| **Supersedes** | `FlowClientPicker` + `FlowProductPicker` + `FlowSlotPicker` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Fields & selection |
| **Vocabulary** | *(field composite)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — **consolidation B (code-verified 3→1)** |

One generic picker for **search/list → select an entity, hiding its GUID** — so admins never see or type a client/product/slot GUID (#853/#857/#864). Verified by reading the three: all share the same shape (source → results/list → pick → a `flow-picker-selected` chip with clear).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Search` | `Func<string,Task<IReadOnlyList<T>>>?` | `null` | Search-driven source (Client). If set → search row. |
| `Load` | `Func<Task<IReadOnlyList<T>>>?` | `null` | List-driven source (Product/Slot). If set → load-on-open list. |
| `ItemTemplate` | `RenderFragment<T>` | — | How to render each option (name/email · title/when · product). |
| `SelectedTemplate` | `RenderFragment<T>?` | — | The chosen chip content. |
| `Selected` / `SelectedChanged` | `T?` | — | Single-select mode (Client/Slot). |
| `OnAdd` | `EventCallback<T>?` | — | Add mode (Product — no persistent selection). |
| `Label`, `Placeholder`, `SearchLabel`, `EmptyText`, `LoadingText` | `string` | — | Labels (i18n-free). |

## Behaviour

- **Two source modes:** `Search` (text query → results, like Client) or `Load` (fetch available on open, like Product/Slot). Exactly one.
- **Two selection modes:** single-select (`Selected`/`SelectedChanged` + clear ✕ on the chip) or add (`OnAdd`, stays open for more).
- **States:** idle · loading (`LoadingText`) · searched-empty (`EmptyText`) · results/list · selected (chip). Search uses the ratified `FlowLineField` search variant (leading icon); results are line-rows (tonal, hairline slits) — the same washi list language as the `FlowSelect` desktop listbox.
- Always **hides the GUID** — the caller gets the typed DTO via the callback.

## Migration (B, verified 3→1)

| Concrete | → mode |
|---|---|
| `FlowClientPicker` (search name/email → select) | `Search` + single-select |
| `FlowSlotPicker` (load upcoming → select) | `Load` + single-select |
| `FlowProductPicker` (load catalog → add) | `Load` + add |

Replace the three with `FlowEntityPicker<Client\|ScheduleSlot\|Product>` + an `ItemTemplate`. **3 components → 1.**

## Composition

- **Composes:** `FlowLineField` (search), the washi list-row language (shared with `FlowSelect` listbox), `FlowButton`.
- **Composed by:** admin booking/CRM/shop/checkout forms.

## Discrepancies / backlog

- Client picker currently uses `FlowInput`+`FlowButton` (explicit Search click); align to live-search on the ratified line-field. Product/Slot load-on-open — unify the loading contract. (#1888)
