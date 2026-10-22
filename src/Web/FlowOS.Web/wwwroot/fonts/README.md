# Bundled fonts — provenance and licence obligations

Every font in this directory is self-hosted and **redistributed**: the browser downloads the `.woff2`
from our origin, and the repository is on a deliberate path to public release (#1080), at which point
these files ship to anyone who clones it. The SIL Open Font License requires the copyright notice and
the licence text to travel *with* the font files when that happens, so they live in
[`licenses/`](./licenses/), beside the fonts they cover.

Nothing here is unlicensed or needs replacing. Every family here is free to use; what #5860 added is
the paperwork that has to accompany them.

## What is here

| Family | Files | Licence | Serves |
|---|---|---|---|
| Zen Kaku Gothic New | `zen-kaku-gothic-new-*` | [`licenses/ZenKakuGothic-OFL.txt`](./licenses/ZenKakuGothic-OFL.txt) | `--sans` — UI, body, labels |
| Zen Kaku Gothic Antique | `zen-kaku-gothic-antique-*` | [`licenses/ZenKakuGothic-OFL.txt`](./licenses/ZenKakuGothic-OFL.txt) | `--num` — numbers, metrics, labels |
| Zen Old Mincho | `zen-old-mincho-*` | [`licenses/ZenOldMincho-OFL.txt`](./licenses/ZenOldMincho-OFL.txt) | `--serif` — headings, names, brand |
| Onest | `onest-cyrillic.woff2` | [`licenses/Onest-OFL.txt`](./licenses/Onest-OFL.txt) | the Cyrillic range of `--sans` (#5003) |
| Spectral | `spectral-*-cyrillic.woff2` | [`licenses/Spectral-OFL.txt`](./licenses/Spectral-OFL.txt) | the Cyrillic range of `--serif` (#5855) |
| Cormorant Garamond | `cormorant-garamond-*` | [`licenses/Cormorant-OFL.txt`](./licenses/Cormorant-OFL.txt) | `--display` — the titles of screens and sheets the boards set in Cormorant (D13-R7; #8201 C1, the start of F-36) |
| Golos Text | `golos-text-cyrillic.woff2`, `golos-text-cyrillic-ext.woff2`, `golos-text-latin.woff2` | [`licenses/GolosText-OFL.txt`](./licenses/GolosText-OFL.txt) | `--sans` and `--num` — all interface text outside the titles (D12-H1, DEC-194, DEC-199; #8250, F-36) |

The two Zen Kaku Gothic families share one licence file because they are one upstream project with one
copyright line, and the two files fetched from it are byte-identical. Zen Old Mincho is a separate
project with its own copyright year, so it gets its own — the three Zen licence *bodies* are the same
OFL text, but the copyright line is the part the licence actually requires to be preserved, and it
differs.

## These are SUBSETS, not the upstream originals

Every file here is a Google-Fonts-served subset, split by `unicode-range` (latin, latin-ext, a
targeted kanji set, cyrillic) rather than a complete font. The OFL permits subsetting — a subset is a
Modified Version — and the derived files still carry the original copyright notice and licence, which
is exactly why `licenses/` exists rather than a bare "these fonts are OFL" line somewhere.

Two of the families do not serve the script their name suggests, which matters when tracing a glyph
back to a licence: `--sans` Cyrillic comes from **Onest** and `--serif` Cyrillic from **Spectral**,
both under the *Zen* family name via `unicode-range`. The reasons are recorded at the `@font-face`
blocks in [`../css/radzen-theme.css`](../css/radzen-theme.css).

## Adding a font

**Adding a `.woff2` here means adding its notice in the same change.** A new family needs a row in
the table above and its licence text in `licenses/`; a new subset or weight of a family already
listed needs neither, because the family's notice already covers it.

This paragraph is the point of the file. The gap #5860 closed was not that anyone chose to skip
attribution — it was that five families accumulated over four issues (#606, #4976, #5003, #5855) and
no step in adding one ever mentioned a licence.

## Golos Text — source, version, licence (#8250)

- **Source:** the npm package `@fontsource-variable/golos-text`, **version 5.3.0** (Golos Text v7 from
  `github.com/google/fonts`, last modified 2025-09-11). The package was used only to fetch the two
  `.woff2` files below; it is **not** a build dependency, and nothing is loaded from a third party at
  run time (CSP `font-src 'self'`, no Google Fonts request).
- **Files:** `golos-text-cyrillic.woff2`, `golos-text-cyrillic-ext.woff2` and `golos-text-latin.woff2`, byte-identical to the package's
  `golos-text-cyrillic-wght-normal.woff2`, `golos-text-cyrillic-ext-wght-normal.woff2` and `golos-text-latin-wght-normal.woff2`. Both are one
  **variable** file (`wght` 400–900), so every weight the CSS asks for — including 650 — is honoured
  exactly instead of being rounded to the nearest static cut.
- **Subsets:** `cyrillic`, `cyrillic-ext` and `latin`; **not** `latin-ext`. `cyrillic` covers the Ukrainian letters
  `Ґ ґ Є є І і Ї ї` (U+0490-0491, U+0400-045F). `cyrillic-ext` is shipped for ONE character the product cannot do
  without: **`₴` (U+20B4, the hryvnia sign)** — it is in no other subset, so without it every price would render the
  sign in a different font (caught in review of #8275). The browser fetches that file only when a `₴` is on the page.
  A character outside these ranges falls through to the next family in `--sans`.
- **Licence:** SIL Open Font License 1.1, Copyright 2019 The Golos Text Project Authors
  (`https://github.com/googlefonts/golos-text`), text in `licenses/GolosText-OFL.txt`.
