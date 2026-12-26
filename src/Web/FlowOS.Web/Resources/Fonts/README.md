# Fonts for the server-drawn link cards (#7545)

Two **variable TrueType** fonts, SIL Open Font License 1.1, the licence text beside each file. They are **embedded in the assembly** (`FlowOS.Web.csproj`, logical names `social-card/…`) and read by
`SEO/SocialCards/SocialCardFonts.cs` to draw the 1200×630 link cards (Open Graph) in `SocialCardRenderer`. They live **outside `wwwroot` on purpose**: everything under `wwwroot` is served as a static
file, and these are for the server's renderer only (owner D52-X20). No network and no system font is used at render time.

The web fonts the pages themselves use are the subsetted `woff2` files in `wwwroot/fonts/` — a different set for a different job (Skia cannot read `woff2`, and the cards need Cyrillic and Latin in one face).

## Source and pinning

Downloaded **2026-11-24** from <https://github.com/google/fonts>, pinned to the commit

`06bfe0d62a98375cb09c942fa18e68bd32cff057`

(`https://raw.githubusercontent.com/google/fonts/06bfe0d62a98375cb09c942fa18e68bd32cff057/ofl/<family>/<file>`), never from `main`.

| File | Family | Upstream path | Bytes | SHA-256 |
|---|---|---|---|---|
| `CormorantGaramond[wght].ttf` | Cormorant Garamond (the card's title) | `ofl/cormorantgaramond/CormorantGaramond[wght].ttf` | 1195560 | `b20b7d9626dd956b2c5e558692ad328b1f19e3275e2782db4fa07670d83f35e0` |
| `GolosText[wght].ttf` | Golos Text (eyebrow, facts, address) | `ofl/golostext/GolosText[wght].ttf` | 184292 | `17bb58fb69aec2dfb047a2ebf52534023e9b688c97a6b7ac795b0a72912c2063` |
| `CormorantGaramond-OFL.txt` | licence of Cormorant Garamond | `ofl/cormorantgaramond/OFL.txt` | 4387 | `60700d351cac4650c51f3f9db318d2a420f8b45052dba2715eb5fec41f0f6956` |
| `GolosText-OFL.txt` | licence of Golos Text | `ofl/golostext/OFL.txt` | 4394 | `ff532f9e8789f09a9fdffc3c0954eedfb0a48be77b2e2eb90f5f82e4f347f50c` |

`sha256sum` of the files in this folder must equal this table; `SocialCardFontFilesGuardTests` checks it, so a changed file is a visible, reviewed change.

## The weights (owner's condition 3)

Both fonts are variable (`[wght]`). SkiaSharp 3.119 had no call that sets a variation axis (not re-checked on 4), but Skia's FreeType backend takes a **named instance** from the high word of the face index, and the weight
and the measured width follow it (a heavier instance is wider and puts more ink on the same text — `SocialCardRendererTests.TheHeavierInstance_IsWider_AndDarker_ThanTheLighterOne`). So no static cuts are needed:

| Font | Named instances used (face index `n << 16`) |
|---|---|
| Cormorant Garamond | 300 (1) · 400 (2) · 500 (3) · 600 (4) · 700 (5) — the title is 600 |
| Golos Text | 400 (1) · 500 (2) · 600 (3) · 700 (4) — the facts are 400, the eyebrow 600, the address 500 |

Both cover Cyrillic and Latin (`SocialCardRendererTests` asks the typeface for `П ї Я є H Q ₴`).

## Changing a font

Pick a new google/fonts commit, download the same four files from it, put the commit and the four SHA-256 values in this file, and run `SocialCardFontFilesGuardTests`.
