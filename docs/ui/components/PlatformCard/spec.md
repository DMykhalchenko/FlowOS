# PlatformCard, PlatformCardSection, PlatformSplit — component spec

Board: `PlatformUsers`, `PlatformLeads` (and the other `Platform*` boards) — the card of the chosen row, #8400 layer 2/4. Decisions: D34-F1, D37-G1.

| piece | what it is |
|---|---|
| `PlatformSplit` | the list and the card zone inside the page of the operator frame. ≥1100 px: the list takes the room, the card stands at its right in a 426 px column (sticky). Below 1100 px only the list is drawn — each page keeps the sheet it opens a row in there. With no row chosen the zone says so (`EmptyHint`) instead of collapsing. |
| `PlatformCard` | an `<aside>` named by its title: `Eyebrow` (kind · time), `Title` (the name), `ChildContent` (the sections), `Actions` (the keys at the bottom, under a hairline). |
| `PlatformCardSection` | a small heading and what the operator may read under it. |

Rules the card does not own but its pages must keep: every action carries a reason and an Audit entry (D37-G1); phones as `••• 12 45`, e-mail as `n•••@gmail.com`, a full contact only for a lead and only by «Показати контакт» (D37-G3, layer 3); no data of students (D37-G2). When a page passes both `ChildContent` and `Actions` it wraps its sections in `<ChildContent>`.

Used by the 15 `/platform/*` pages from layer 4 of #8400; layer 2 only adds the components and their tests.
