# FlowIcon — spec

> **D33 (DEC-300, owner 2026-10-13):** the line is 1.1 px on screen at every size, an optional `State` modifier in the corner (14 base+state pairs as a separate package), the menu tiles on FlowIcon, the Lucide and Solar adapters removed, the `aria-label` on the button.

| field | value |
|---|---|
| **Type** | `FlowIcon` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowIcon.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §8 — Icons · TRC-ICON-SYSTEM-001 / TRC-ICON-ADAPTER-001 |
| **Vocabulary** | *(icon primitive)* |
| **Board** | `canvas/AppIcons.html`, `canvas/IconAudit.html`, `canvas/IconLearning.html`, `canvas/StatesLight.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

Washi icon system — thin **mono-line** icons, round caps/joins, `stroke: currentColor`, `viewBox 24×24` (2px padding, live 20×20). Requested by **semantic name** from `FlowIcon`'s own glyph `@switch` (inline SVG, offline-safe; the Solar adapter and `IIconRegistry` were removed, #7549) — never a library glyph name at the call site.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Name` | `string` | — | **EditorRequired.** Semantic name (`feed`, `calendar`, `profile`, `class`, `payment`, `students`, `bell`, `search`, `settings`, `crown`, …). |
| `Size` | `int` | `20` | Px. Optical tier: **sm ≤18** (minimal) · **md 19–27** (moderate) · **lg ≥28** (full detail). |
| `Decorative` | `bool` | `false` | When `false` the SVG is self-labelled (`role="img" aria-label="{Name}"`) — the default, correct for a standalone icon. Set `true` when the icon only decorates an **already-labelled** parent (an icon-button with its own `aria-label`); it then renders `aria-hidden="true"` and drops `role`/`aria-label`, so a screen reader announces the parent once instead of the parent **and** the icon (#2790). |
| `State` | `FlowIconState?` | `null` | **D33-I2 (DEC-300).** Optional status mark in the top-right corner, one per icon: `Plus` · `Check` · `Clock` · `Cross` · `TakeDot` · `FireDot`. `null` renders the base glyph exactly as before. See *Status modifier* below. |

## Behaviour (§8)

- **A11y:** a `FlowIcon` labels itself by `Name` by default. Inside a labelled control the icon is redundant to that label and must be `Decorative="true"` — otherwise the control double-announces (its `aria-label` **and** the icon's). Standalone icons stay self-labelled (default).

- **Line weight is 1.1 px on screen at every size (D33-I1, DEC-300).** `_sw = 1.1 × 24 / Size` — the viewBox is 24, so the stroke renders as a constant 1.1 device-px once the svg scales to `Size`; the sm/md/lg tiers now gate only which detail lines a glyph draws, not its weight (replacing the old 1.3/1.5/1.75 gradient). The `role-*` outlines keep their own tier-varying weight (they are filled, not stroked — below).
- One accent fill permitted, otherwise no fills. `currentColor` — inherits state colour; optional take-glow only when the icon **is** the accent (never colour-as-meaning alone).
- **Status modifier — `State` (D33-I2, DEC-300).** An optional mark in the top-right corner, one per icon, set by `State` (default none = base unchanged). The sign is **⌀6.6 centred at (18.5, 5.5)**; the base glyph is cleared behind it by a **⌀11.2 cut-out (1.5 gap)** so the two never touch, applied through an SVG `<mask>` whose id is **unique per instance** — two icons on one page must not share a mask. The signs: `Plus` (add), `Check` (done / arrived), `Clock` (waiting / soon), `Cross` (cancelled), `TakeDot` (new), `FireDot` (needs action). A sign is drawn at the base's own stroke-width and `currentColor`; **only the dots carry colour** — `TakeDot` → `--take`, `FireDot` → `--fire` (both themes). Colour is never the only signal (D33-I5): the state is duplicated in a word and the icon-only button carries the Ukrainian `aria-label`. Bases are drawn so the corner under the state carries no meaning. The 14 base+state **pairs** (D33-I3) are drawn in #7548 — see *The 14 base+state pairs* below; #7547 built the mechanism.
- **The `role-*` set is the one exception to "stroked, not filled" (#4798).** Those three are the owner's own drawings traced as outlines, so they are `fill: currentColor` and the svg's `stroke-width` does not reach them; they carry their own fit transform and their own tier-varying outline weight instead. Rules for changing them — the reference file first, never the path data — are in `icon-system-spec.md` → *Role icons*.
- **That outline weight is per TIER and, for one glyph, per GLYPH (#4839).** Measured ink coverage of the 24 box: teacher 18.2%, `bell` 16.2%, host 15.0%, **student 9.3%** — the narrow standing figure reads far lighter than its siblings in the same row, and scaling cannot correct it (it would need ~26 units of height in a 24 viewBox). So `role-student` carries a constant boost on top of its tier weight. `RoleIconTests` pins the ORDER — student is never lighter than its siblings — never the constant, so retuning stays a design decision. Full measurements and the stated residual (teacher is still heaviest) in `icon-system-spec.md` → *Role icons*.
- **The seven social marks are the ONLY brand marks in this set, and they are a named exception (#5514).**
  Owner ruling, 2026-09-10: *«использовать брендовые кнопки, можно монохром»*. `instagram` · `telegram` ·
  `facebook` · `tiktok` · `youtube` · `viber` · `website` exist so `/p/{slug}`'s toolbar can carry a
  practitioner's own accounts, and a network is recognised by its mark and by nothing else — which is
  exactly what the labelled rows this replaced could not do. The system's own rule everywhere else is
  that an icon is a washi drawing rather than somebody's logo; this is where that bends, on the record.
  Three constraints hold and keep them admissible:
  1. **Monochrome, per the ruling.** `stroke: currentColor`, no brand colour, no gradient — the page they
     serve admits no element colour outside the mastery map.
  2. **Redrawn on THIS grid**, at the same 24 viewBox and the same tier weights as every other glyph, so
     a row of them reads as one set of keys rather than as a pasted logo strip. They are simplified
     silhouettes, not traced trademarks. **Never swap one for an official asset** — that brings back the
     colour and the filled shapes «монохром» rules out.
  3. `website` is a **globe, not a mark** — the row it labels («Сайт») has no brand to carry.
  Their call site pairs each mark with the network's **name**, like every other key on that toolbar — an
  earlier icon-only version was replaced by the owner's second ruling the same day, so `/p/{slug}` keeps
  *icon + label* everywhere after all. The glyph is `Decorative` there because the key carries its own
  `aria-label`; that is the page's decision, recorded in `docs/ui/pages/p/[slug]/spec.md` → *Соцмережі*.

- **Container shapes are one family:** type → **squircle** (thin contour, type colour); person → **nebula/circle** (not from the icon set — see [FlowAvatar](../FlowAvatar/spec.md)); shell-chrome / standalone / empty-state lead → **crest** (thin `currentColor` ring via the global `.s-crest` utility). **NavDock keeps bare icons.** Never containers on data-dense list rows.

## Composition

- **Composes:** its own inline SVG glyphs (no registry).
- **Composed by:** `FlowButton`/keys, `FlowDock`, `FlowFeedItem`, fields (search lead), empty states — everywhere an icon appears.

## Discrepancies / backlog

- **#5404 — new `feedback` icon.** A speech-bubble outline (tail bottom-left), generic line-icon style, added for `FlowAccountMenu`'s «Зворотній зв'язок» row. Registered in `FlowIcon.razor`'s switch and in the "Required glyph set" list in `../../icon-system-spec.md` (the actual source-of-truth for the glyph roster — this file documents the component's API/behaviour, not an enumeration of every registered name).
- **#6490 — new `crown` icon.** The «Розблокувати Pro» row's account-menu glyph, added when the retired workspace-grid tile it replaces was removed — reuses `WorkspaceTileIcons`' own verbatim-Lucide crown path (raw `<path>` data, not hand-drawn like this file's other cases) for visual continuity with the surface it left. Registered in `FlowIcon.razor`'s switch only; not yet added to `../../icon-system-spec.md`'s glyph roster (same follow-up gap the `feedback` entry above already flags for that file).
- **#6836 — new `home` and `log-in` icons.** The public header's two icon keys (`LandingLayout`: signed-in return-to-app, anonymous sign-in). `home` is a house outline (roof, walls, door); `log-in` is an arrow crossing into a CLOSED door outline — `exit_to_app` is an open bracket and reads as leaving, so it was not borrowed. Registered in `FlowIcon.razor`'s switch; both always-on detail (the keys only render at the nav tier, 22px). Roster entry in `../../icon-system-spec.md`.
- Some surfaces still inline raw `MarkupString` SVGs instead of `FlowIcon` semantic names — `FlowDock.razor:158-163` (close/guide/check) and `FlowRing.razor:124-130` (lock/check). Route them through `FlowIcon` for one source. (#1884) *(citation corrected, canon-rot sweep #2460: the lock/check glyphs are no longer in `SettingsCategoryDrum` — that is now a ~20-line `FlowRing` adapter with no SVG; the raw glyphs moved into `FlowRing`.)*
- Confirm the `.s-crest` utility is the single source (canon §8) and used for shell/empty-state lead icons. (#1884)

## The 14 base+state pairs (D33-I3, DEC-300, #7548)

Board: `canvas/IconAudit.html`, the matrix «Основа × стан»; the highlighted cells are the pairs, in code `<FlowIcon Name="calendar" State="check" />` — the same component, no new name per pair.

| base | states (the word beside the icon) |
|---|---|
| `calendar` | `Plus` нове заняття · `Check` мої записи · `Clock` нагадування · `Cross` скасоване |
| `person` | `Plus` запросити · `Check` прийшов · `Clock` у черзі |
| `mail` | `TakeDot` непрочитане |
| `studio` | `Plus` нове місце · `FireDot` призупинено |
| `ticket` | `Check` активний · `Clock` закінчується |
| `bell` | `TakeDot` нове · `FireDot` потребує дії |

- **The bases are drawn on the board's geometry** (`pair:*` cases in `FlowIcon.razor`) so the corner carries no meaning: the ⌀11.2 cut-out at (18.5, 5.5) takes nothing the glyph needs. `calendar`, `mail` and `bell` keep their existing glyph with no `State` (the other names are untouched, D33-K-I2) and use the board's base only when a `State` is set; `person`, `studio` and `ticket` had no glyph before (they drew the fallback circle) and always use it.
- **The signs are the board's**, not an approximation: plus `M18.5 2.4v6.2M15.4 5.5h6.2`, check `M15.6 5.6l2 2 3.6-3.8`, clock ⌀6.6 with its hands, cross `M16.3 3.3l4.4 4.4M20.7 3.3l-4.4 4.4`, dots ⌀5.4 (`--take`, `--fire`). The other combinations of the matrix are allowed and render, but nothing draws them until a surface needs one.
- Rendered at 16, 20 and 24 px in both themes: the line stays 1.1 px on screen (`FlowIconTests`), the colour is `currentColor`, only the dots carry colour.
- **`learning` (a book), the one new base of D33-I3** — board `canvas/IconLearning.html`, ratified by the owner (PR #11441): an open book, two pages and the spine, below the corner so a `State` cut-out removes nothing. A new name, so it always draws the book; no surface uses it yet, and where it stands is decided with the surface that asks for it.

## Names added by #7181

`inbox` (the notifications entry — the `mail` envelope), `key`, `digest`, `import`, and the **handshake family** `studio-collaboration`/`collaboration` · `collaboration-join` · `collaboration-lease` · `collaboration-rent`. Which row uses which is the table in [`AssistRow`](../AssistRow/spec.md) → *Which icon means what*. The handshake outline is Lucide's *handshake* (ISC licence, compatible with Apache-2.0), redrawn inline.

## Names added by #8251

`pause` — two bars (`M9 6v12M15 6v12`, stroke 2), the glyph of the «Пауза» / «Призупинити» keys on `SlotPause` and `PauseSheet`; `play` — a plain triangle for «Відновити», the key of a paused class, which no board draws yet (`SlotDetail/spec.md` → *The dock*). `pause_circle` stays the subscription/collaboration state glyph.

**`wallet` (#8301, D52-E9)** — a wallet outline (rect 16 × 12 and a clasp), the glyph of the «Зберегти як» key on the booked class sheet; `wallet-out` stays the glyph of a payout.
