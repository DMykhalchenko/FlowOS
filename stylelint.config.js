// SPDX-License-Identifier: Apache-2.0
//
// stylelint over every tracked .css file (FlowOS#4206). 136 files today: 133 scoped .razor.css, plus
// wwwroot/css/{app,radzen-theme}.css and the Telegram Mini App's own sheet. All hand-written, none
// vendored.
//
// SCOPE — form, never token values. The canon (docs/ui/component-canon.md, page-canon.md) and the
// docs/ui token-fidelity guards are the authority on WHICH token a surface may use and what it is
// worth; stylelint's job stops at whether the file parses and the selector can match. Every rule
// disabled below carries the reason it is disabled — do not add a bare `null` here.
//
// Baseline measured 2026-08-20 on stylelint-config-standard: 1593 findings over 132 of 136 files.
// 1584 came from the sixteen rules turned off below — thirteen stylistic/notation, three real-but-
// deferred — each for a stated reason. The remaining 9 were real and are FIXED, not suppressed; two of
// them were shipped defects the linter found on its first run:
//   * radzen-theme.css:424 — a `*/` inside `--sp-*/` closed a comment early, and Chromium's error
//     recovery then swallowed the declaration up to the next `;`, which was `--r-sm`. Measured in
//     headless Chromium: `--r-sm` resolved to empty and `border-radius: var(--r-sm)` computed to 0px
//     at all 14 of its call sites, across 11 tracked stylesheets. The token is declared nowhere else,
//     and the canon puts it at 8px (docs/ui/design-tokens.md) — so the CSS was declaring the canon and
//     silently losing it. (Count the SOURCES: `grep -rl` over the working tree answers 35, because it
//     also walks obj/**, where every scoped sheet appears again as a build intermediate.)
//   * two `:global(...)` selectors — a CSS-Modules construct Blazor does not implement. It is copied
//     through into FlowOS.Web.styles.css verbatim, where no browser understands it, so both rules had
//     never once applied. Both were DELETED rather than repaired: being invisible is why nobody
//     noticed component-canon forbids each of them (§2 "No `box-shadow` for depth"; a dock-plate key
//     marked by "take colour only — no bold/glow"). A rule that never rendered cannot be assumed to be
//     intent worth restoring — check what superseded it. See each file for the full note.
//   * two duplicate `--key-press` declarations, one per theme block — invisible until the comment was
//     closed, because the parse error had been hiding everything below it in that file. Fixing one
//     finding is what surfaced the next, which is the argument for the gate over a one-off sweep.
module.exports = {
  // Vendored third-party sheets are not ours to fix (FlowOS#7710). leaflet.css was added under
  // wwwroot/lib on 2026-09-30 (#6506) and carried 1.6k bytes of findings against rules written for
  // hand-authored CSS, which turned `dev.ps1 lint` — and so `ci` and `ci-fast` — red on main. The
  // header's «none vendored» was true when it was written. Build output stays out as for eslint.
  ignoreFiles: ['**/wwwroot/lib/**', '**/obj/**', '**/bin/**'],
  extends: 'stylelint-config-standard',
  rules: {
    // Blazor CSS isolation's own pseudo-element for reaching into a child component's markup. It is
    // the sanctioned way to style what `<FlowIcon>` renders, so it must not be an unknown word.
    'selector-pseudo-element-no-unknown': [true, { ignorePseudoElements: ['deep'] }],

    // BEM, which is the convention every class in the repo already follows: block, optional __element,
    // optional --modifier (`.cl-status-pill--invited`, `.disc-tag--wood`). The stock pattern rejects
    // the `--modifier` half, which was 324 of the baseline findings across 215 distinct classes.
    'selector-class-pattern': [
      '^[a-z][a-z0-9]*(-[a-z0-9]+)*(__[a-z0-9]+(-[a-z0-9]+)*)?(--[a-z0-9]+(-[a-z0-9]+)*)?$',
      { message: 'Expected class selector to be kebab-case BEM: block__element--modifier' },
    ],

    // Neither setting of this rule is right for this codebase, so it decides nothing useful. Plain
    // `lower` rejects `currentColor` (9 sites — the canonical spelling in every spec and in the canon);
    // `camelCaseSvgKeywords` fixes those and then demands `color-mix(in srgb, …)` be spelled `sRGB`,
    // the SVG filter keyword, in 71 places where the CSS Color 4 colour space is meant — plus it
    // lowercases `Georgia` in a font stack, where the case belongs to the family's name.
    'value-keyword-case': null,

    // ── Formatting. Disabled because the repo has no CSS formatter: `dotnet format` does not touch
    // .css, so these rules would be a standing manual chore over 132 files with nothing to apply them
    // mechanically, and blank-line placement is not a defect class.
    'comment-empty-line-before': null,
    'rule-empty-line-before': null,
    'at-rule-empty-line-before': null,
    'declaration-empty-line-before': null,
    'custom-property-empty-line-before': null,
    // Short single-purpose rules are deliberately written one per line so that ladders and token
    // tables read as tables (`.fc-depth-1 { --k: .90; opacity: .90; }` — FlowCard's depth scale).
    'declaration-block-single-line-max-declarations': null,

    // ── Value notation. The mockups and canon in docs/ui are written in `rgba()` and `(max-width:)`;
    // rewriting only the code to the modern spelling would make code and canon disagree on sight for
    // zero rendered difference. Which token a value uses stays the canon guards' call, not this file's.
    'alpha-value-notation': null,
    'color-function-notation': null,
    // stylelint-config-standard 40 (#12656): the same notation question asked again (`rgba()` -> `rgb()`), 181 sites.
    'color-function-alias-notation': null,
    'media-feature-range-notation': null,

    // ── Vendor prefixes are load-bearing here. app.css declares BOTH the standard `scrollbar-width`
    // and the `::-webkit-scrollbar` block on purpose (component-canon §4, #3355): exactly one of them
    // paints per browser, and the comment there says not to delete either as dead code.
    'property-no-vendor-prefix': null,
    'selector-no-vendor-prefix': null,

    // Collapsing `top/right/bottom/left` into `inset` (or the two `overflow-*` into one) is a pure
    // brevity rewrite with no rendered difference — and three of the five sites are blocks where each
    // longhand carries its own measured comment (FlowUpload's `top: auto`, #4146: "the first pass
    // shipped without this line and the crop keys came back at y=451 on a 844px viewport"). A rule
    // that can only be satisfied by deleting that explanation is not worth what it buys.
    'declaration-block-no-redundant-longhand-properties': null,

    // ── Real smells, deliberately deferred rather than suppressed — each fix is a cascade edit with a
    // visual consequence, which is not what a linter-adoption change should be carrying. Tracked in
    // FlowOS#4238.
    'no-descending-specificity': null,
    // The repo splits one selector across separate concern-labelled blocks on purpose, so that the
    // comment explaining an override sits with the override (FlowCard's depth ladder). Merging them
    // would drop that explanation. MainLayout's `.flow-hact` split (#1973/#2609) was folded back into
    // one block by #6187 once the override it separated (a padding tweak) no longer existed.
    'no-duplicate-selectors': null,
    // `:not(a, b)` is the newer list form; the repo's chained `:not(a):not(b)` has the wider support.
    'selector-not-notation': null,
    // stylelint-config-standard 40 (#12656) flags `clip` (the visually-hidden pattern) and `word-break: break-word`:
    // deprecated, still rendered by every current browser. Replacing them is a visual change on 11 surfaces, so it is
    // its own task (#12657), which turns both rules back on.
    'property-no-deprecated': null,
    'declaration-property-value-keyword-no-deprecated': null,

    // stylelint-config-standard 40 (#12656) found two REAL defects with it: FlowUpload's `font: 500 .75rem/1 inherit`
    // and `font: 600 .8125rem/1.2 inherit`. A CSS-wide keyword cannot stand as one part of a shorthand, so the browser
    // drops the whole declaration and both captions never got their size or weight. The fix is a visual change, so it
    // is in #12657, which turns this rule back on.
    'declaration-property-value-no-unknown': null,
  },
}
