# FlowEntityPicker&lt;T&gt; — spec (consolidation target)

| field | value |
|---|---|
| **Type** | `FlowEntityPicker<T>` *(new — generic)* |
| **Supersedes** | `FlowClientPicker` + `FlowProductPicker` + `FlowSlotPicker` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Fields & selection |
| **Vocabulary** | *(field composite)* |
| **Board** | `canvas/SelectPhone.html`, `canvas/SelectDesk.html`, `canvas/PickerRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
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
| `EmptyActions` | `RenderFragment?` | `null` | Renders below the no-match message — component-canon §4's "one relevant action" (#6245). `FlowClientPicker` is the only current caller: an inline create-new-person form over `Client.Create()`. Slot/Product pickers leave it unset. |

## Behaviour

- **Two source modes:** `Search` (text query → results, like Client) or `Load` (fetch available on open, like Product/Slot). Exactly one.
- **Two selection modes:** single-select (`Selected`/`SelectedChanged` + clear ✕ on the chip) or add (`OnAdd`, stays open for more).
- **States:** idle · loading (`LoadingText`) · searched-empty (`EmptyText`) · results/list · selected (chip). Search uses the ratified `FlowLineField` search variant (leading icon); results are line-rows (tonal, hairline slits) — the same washi list language as the `FlowSelect` desktop listbox.
- **Searched-empty can carry `EmptyActions` (#6245).** Both true-empty (nothing searched yet, `AutoLoad`) and no-results (a query matched nothing) land on the same branch, so a caller supplying `EmptyActions` gets one action rendered under `EmptyText` in either case — never two different empty surfaces to design for. Styled as component-canon §4's "one relevant action" (take colour only, no fill/border/glow), not the page-level `FlowEmptyState` block, which is documented for page/settings/detail surfaces, not a field.
- **Result-row typographic hierarchy (#6184):** when a caller supplies an `ItemTemplate`, each result row is a **two-line list-row**, not an equal-weight table row — primary line large/bold (the entity's name), secondary line small/muted (its contact — email or phone). Same shape as `FlowParticipants`' own `.fp-row` (name + detail), which sits directly below this picker in the EventDetail add-participant flow — the two lists read as one visual language rather than two. A caller with no `ItemTemplate` still renders through the legacy `FlowDataGrid` path (below) until it migrates. **`FlowSlotPicker` migrated in #6740** (owner review 2026-10-01): primary line the event's title, secondary line when it starts (studio time). Capacity is not on the row — it is the hall's total, not the seats left, so it never helped pick an event. **`FlowProductPicker` migrated in #13480**: primary line the product, secondary line its category and price; the whole row adds it. `FlowClassCheckoutPicker` and `FlowShopOrderCheckoutPicker` are the callers still on the grid.
- **List mode has no mandatory help line (#6740).** `Help` renders only when a caller sets one; `FlowSlotPicker` no longer does — its label names the field and the rows speak for themselves.
- **No string literal reaches the markup (#6742).** The generic picker's labels are caller-supplied (i18n-free) but every wrapper (`FlowSlotPicker`, `FlowProductPicker`, `FlowClassCheckoutPicker`, `FlowShopOrderCheckoutPicker`) resolves its label, help, loading/empty text and grid headers from `SharedResource` (`Picker.*`, uk + en); `Columns` is optional when `ItemTemplate` is supplied. The slot field reads «Подія» everywhere, including `/admin/bookings/new`.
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
- **Composed by:** admin booking/CRM/shop/checkout forms — including `FlowClassCheckoutPicker` (#6443, `Load` + single-select over `CheckoutableOccurrenceDto`, backing `/admin/payments/checkout`'s optional class picker), a fourth thin wrapper alongside the three below.

## Discrepancies / backlog

- **Search is still click-driven, not live** *(narrowed, canon-rot sweep #2460)*. The field itself is already the ratified line-field — `FlowEntityPicker.razor:29` uses `FlowLineField`, and `FlowClientPicker.razor:9` is now a thin wrapper over the generic picker (the old "uses `FlowInput`" half is resolved). What remains: the search still fires on an **explicit «Search» `FlowButton` click** (`FlowEntityPicker.razor:33-37`) instead of live-searching as you type; Product/Slot still use `AutoLoad`. Align to live-search and unify the loading contract. (#1888)
- `FlowEntityPicker.razor` is one of the last `FlowField` call sites left before `FlowInput`/`FlowField` can be retired (see [FlowLineField](../FlowLineField/spec.md)).
