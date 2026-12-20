# FlowKeyRow — spec

| field | value |
|---|---|
| **Type** | `FlowKeyRow` — a row contract, not a wrapper: the `data-key-row` attribute, `key-row-fit.js`, the shared `.fkr-*` rules in `app.css`, and the `FlowKeyRowToggle` key |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowKeyRowToggle.razor` · `src/Web/FlowOS.Web/wwwroot/js/key-row-fit.js` · `.fkr-*` in `src/Web/FlowOS.Web/wwwroot/app.css` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §3b — Key-row overflow · §1 (44px target) |
| **Vocabulary** | Key row |
| **Board** | `canvas/DockFour.html`, `canvas/EventReview.html`, `canvas/FocusFlow.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#6835, owner request + ruling 2026-10-02) |

A **key row** is a one-line run of equal keys (glyph over caption) — `/p/{slug}`'s `pub-plate` and `/s/{slug}`'s social row today. This contract says what such a row does when the keys do not fit one line. It exists once so the two surfaces cannot drift: until #6835 each wrapped to a second row on its own CSS, with a hairline rule that could not know which key began the wrapped row.

## The ladder — three states, always in this order

| State | When | What the person sees |
|---|---|---|
| **1 · full** | every key fits one line with its caption | glyph over caption, equal width, hairline between — today's look |
| **2 · icon-only** | the captions do not fit, the bare keys do | **captions hidden on ALL keys at once** (never one by one — the row never reads mixed); keys stay equal width, one line, never wrap |
| **3 · grouped** | even the bare keys do not fit one line | the first **group** of keys plus a **toggle**; expanding shows every group, collapsing returns to the first |

State is a function of the row's own width and its key count — never of the viewport — so the same row inside a narrower parent steps down by itself.

### State 2 — captions
- `data-captions="off"` on the row; the caption `<span>` is `display:none`, the glyph stays. Visible keys keep their **accessible name** — the existing `aria-label` sentence («<name> — <network>, opens in a new tab») is the name; a key whose name was its visible caption (Follow, Share on the plate) gains an `aria-label` equal to that caption. Names never depend on the state.
- Hit area stays **≥ 44 × 44px** (§1): an icon-only key's width floor is 44px, its height is unchanged.
- Visible focus ring is unchanged (`outline: 2px solid var(--take)`).

### State 3 — equal groups
- With `c` = how many 44px cells fit one line, `p` = the pinned keys and `n` = the keys that may hide: the first line holds the pinned keys, one group and the toggle, so a group is at most `m = c − p − 1` keys; `r = ceil(n / m)` lines and `g = ceil(n / r)` per group. The groups are **as equal as integers allow** — 9 icons where 6 fit a line → **5 + 4**, never 6 + 3 (owner ruling).
- **Pinned keys** — a key that is an action of the surface, not a member of the run (the plate's Follow and Share) — **never hide**: they count toward the line but are not in `n`, and keep their place on the first line in every state.
- Collapsed: the first group + the toggle (right after the group), one line. **Expanded (owner, 2026-10-02: «равномерное заполнение»): uniform fill** — every key and the toggle become one grid of equal columns, spread over the fewest lines that fit and as evenly as integers allow (`cells = keys + toggle`, `lines = ceil(cells / c)`, `columns = ceil(cells / lines)`), so a key is the same width on every line; the pinned keys take their DOM place instead of staying on line 1; the toggle is the last cell and its label flips.
- **The toggle** is a key like the others (glyph, `FlowIcon`), **≥ 44 × 44px**, with `aria-expanded` and `aria-controls` naming the hidden keys' container, and a real accessible name: «Ще N» / «Сховати» (a count, never «more»). It **exists only when something is actually hidden** — in state 1 and 2 it carries the `hidden` attribute, so it is absent from layout and from the accessibility tree.
- No mixed state: expanding does not bring captions back; state 2's rule holds inside state 3.
- Hairlines are drawn **per line** by the script (`data-line-start` on the first key of each line), so a wrapped line's first key carries none — the stray leading hairline the old `:first-child` rule accepted is gone.

### Why this is measured, not pure CSS
The ask was «prefer a container query on the row». A container query compares a width with a **literal** — it cannot compare it with `n × 44px`, where `n` is a count the markup knows and the stylesheet does not, because `var()` is not allowed inside a container condition. Pure CSS would need a hand-written rule per (count × width) pair, and still could not derive the **equal group size** (`ceil` of a ratio of two measured numbers) nor the toggle's presence. So the one measurement is JS, in the shape `OptionPicker` already ratified (TS-001 §6, `opt-overflow.js`): a `ResizeObserver` writes **attributes only** — `data-captions`, `data-state`, `--fkr-group` — no .NET callback, and CSS does the rest. Before the script runs the row renders state 1, the current look, so a no-JS or pre-hydration visitor sees what they saw before.

## API (`FlowKeyRowToggle`)

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `HiddenCount` | `int` | — | **EditorRequired.** The number of keys currently out of view, for the «Ще N» name. |
| `ControlsId` | `string` | — | **EditorRequired.** Id of the container holding the hideable keys (`aria-controls`). |

The row carries `data-key-row`, `data-key-count`, and marks each hideable key `data-key-hideable`; pinned keys are unmarked.

## Surfaces

| Surface | Spec | Row |
|---|---|---|
| `/p/{slug}` | [`pages/p/[slug]/spec.md`](../../pages/p/[slug]/spec.md) | `pub-plate` — Follow and Share pinned, social keys hideable |
| `/s/{slug}` | [`pages/s/[Slug]/spec.md`](../../pages/s/[Slug]/spec.md) | `sh-social` — every key hideable |
| `PractitionerDetail` | [`../PractitionerDetail/spec.md`](../PractitionerDetail/spec.md) | the key group of #7218: «Переглянути» · the networks · the heart (pinned), `data-key-row` with `FlowKeyRowToggle` |

**Not rows of this shape:** `Home.razor`'s footer accounts are word links in a nav cluster (no glyph, no equal width); `StudioSettingsBody` / `ProfileSocialLinksEditBody` are forms of line-fields. Neither is touched.

## Open question for the owner
The ruling says «hide the overflow … show / hide the hidden icons». This spec reads **collapsed = one group, one line** (first group + toggle) — the same thing here as «one line's worth». If the owner meant that the collapsed state shows *more* than the first equal group, say so.
