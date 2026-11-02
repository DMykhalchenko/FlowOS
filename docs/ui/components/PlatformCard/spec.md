# PlatformCard, PlatformSplit — component spec

Board: `PlatformUsers`, `PlatformLeads` (and the other `Platform*` boards) — the card of the chosen row, #8400 layer 2/4. Decisions: D34-F1, D37-G1.

| piece | what it is |
|---|---|
| `PlatformSplit` | the list and the card zone inside the page of the operator frame. ≥1024 px: the list takes the room, the card stands at its right in a 340–420 px sticky column. Below it the list is the screen and the card takes its place once a row is picked (`Picked`), as the lead panel did on a phone; a page that opens a sheet there passes nothing. With no row chosen the zone says so (`EmptyHint`) instead of collapsing. |
| `PlatformCard` | an `<aside>` named by its title: `Before` (the way back on a phone), `Eyebrow` (kind · time), `Title` (the name), `ChildContent` (what the operator may read), `Actions` (the keys at the foot). From 1024 px it is the board's glass panel (D52-L2), the look the lead panel always had. |

Rules the card does not own but its pages must keep: every action carries a reason and an Audit entry (D37-G1); phones as `••• 12 45`, e-mail as `n•••@gmail.com`, a full contact only for a lead and only by «Показати контакт» (D37-G3, layer 3); no data of students (D37-G2). When a page passes `Before`, `ChildContent` or `Actions` it wraps each in its own tag (`<ChildContent>`).

First caller: `/platform/conversion-leads` (its own panel moved onto the card in layer 2 of #8400); the other pages follow in layer 4.
