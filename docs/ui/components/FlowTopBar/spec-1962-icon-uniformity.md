# FlowTopBar — lang/theme icon-system unification (#1962)

| field | value |
|---|---|
| **Type** | Not a new component — `FlowThemeSwitch.razor`, `FlowLanguageSwitcher.razor`, `MainLayout.razor` markup |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §1 (the OS shell — top-bar) |
| **Mockup** | the old `mockup-1962-icon-uniformity.html` (removed, #8174 — see `board-index.md`) |
| **Status** | spec-done, pending team approval — see #1962 |
| **Related** | #1970 (bug batch), #1973/#1978 (divider + icon-only-at-all-widths fix, merged — explicitly did not touch lang/theme), #1962 (this) |

## Why this doc exists

Per team process: visual/canon changes need spec+mockup before code. #1962 diagnosed the root cause in code already: `FlowThemeSwitch.razor` and `FlowLanguageSwitcher.razor` render outside the shared `FlowIcon` washi system (`FlowIcon.razor`: viewBox 24×24, thin mono-line, round caps/joins, `stroke-width` by size tier — TRC-ICON-SYSTEM-001), while the bell/gear/logout cluster next to them uses `<span class="s-crest"><FlowIcon Name="..." Size="24" /></span>`. Two visual systems sit side by side in one row.

## Confirmed in code

- `FlowThemeSwitch.razor` draws its own inline `<svg viewBox="0 0 16 16">` (sun-rays / moon-crescent, `stroke-width="1.5"`), sized to 40×40 with CSS forcing the rendered SVG to 24×24 — a different viewBox, stroke weight, and glyph style than `FlowIcon`.
- `FlowLanguageSwitcher.razor` renders a **text badge** ("EN"/"UA"), not an icon at all — structurally different from the other four controls, not just a styling mismatch.
- `FlowIcon` already has a `"theme-toggle"` glyph (a sun/rays circle, tiered by size) defined in the icon pack — but it is **not used anywhere in the app today**. `FlowThemeSwitch` could adopt it directly.
- There is **no moon/crescent glyph** in the `FlowIcon` pack. The current custom SVG shows sun-when-dark (click → light) / moon-when-light (click → dark) — a two-state affordance. Adopting `theme-toggle` as-is only covers one state; preserving the two-state indicator needs a new icon.

## Decisions needed (this doc proposes a default; team confirms in the mockup review)

### Q1 — Theme toggle: one static icon, or a real sun/moon toggle?

- **(a) Recommended — add a `"moon"` glyph to the `FlowIcon` pack**, matching the pack's own house style (thin mono-line, round caps, viewBox 24×24, tiered detail like `theme-toggle` already does). `FlowThemeSwitch` swaps between `FlowIcon Name="theme-toggle"` (dark → shows sun, click for light) and `FlowIcon Name="moon"` (light → shows moon, click for dark), preserving today's two-state affordance while moving onto the shared system.
- **(b) Simpler — single static `theme-toggle` icon for both states.** Loses the directional (what-you'll-get) affordance the current custom SVGs have. Zero new icons, smallest change.

### Q2 — Language switcher: convert to an icon, or unify the wrapper only?

- **(a) Recommended — keep the text badge (EN/UA), unify the *wrapper*.** There is no universal icon for an arbitrary language code (a flag glyph would misrepresent Ukrainian↔Ukraine vs. language, and washi canon avoids flag iconography); wrap the existing text button in the same `.s-crest`-equivalent sizing (40×40 hit target, same hover/focus treatment, same rhythm as the icon buttons) so the cluster reads as one coherent tray by *size and spacing*, the way an OS tray mixes icons and short text badges (e.g. a clock) without it reading as inconsistent.
- **(b) Icon + text** — a small globe/language glyph next to the "EN"/"UA" text. More visual noise in an already-tight cluster; not recommended.

## Proposed target (per the mockup)

- `FlowThemeSwitch`: `<span class="s-crest"><FlowIcon Name="@(_isDark ? "theme-toggle" : "moon")" Size="24" /></span>`, same `.flow-hact`-style button shell as bell/gear/logout (40×40, no visible border/background at rest, `--take` colour on hover — matching existing `.flow-theme-switch` hover behaviour, just retargeted at the new glyph).
- `FlowLanguageSwitcher`: same 40×40 shell, text content unchanged, sizing/hover/focus treatment brought in line with `.flow-hact`/`.s-crest` (it partially already matches — `.flow-lang-cycle` is already 40×40 per its own comment "Height matches FlowThemeSwitch (32px) so the header utility cluster keeps a single rhythm" — confirm actual computed sizing matches after the theme-switch change, since the theme switch itself changes).
- Cluster order unchanged: lang → theme → sep → bell → sep → gear → sep → logout (page-canon §1).
- Verify in both light/dark themes and desktop/mobile top-bar widths (existing icon-only-at-all-widths rule from #1973 already applies here).

## Explicitly NOT in scope

- Re-litigating the bell/gear/logout treatment (already canon, already correct).
- The divider/gap issues from #1970 — tracked separately under #1973 (header items), pending a repro from Smith.
- Any broader top-bar restructuring beyond the two controls named in #1962.

## Mockup

the old `mockup-1962-icon-uniformity.html` (removed, #8174 — see `board-index.md`) — static HTML/CSS, washi tokens. Shows the top-bar action cluster **before** (mixed 16px hand-drawn SVG + text badge sitting next to 24px `FlowIcon`-styled buttons) and **after** (Option 1a/2a applied: `moon`/`theme-toggle` pair on the shared icon system, language badge in a matching 40×40 shell) side by side, in both light and dark tokens.
