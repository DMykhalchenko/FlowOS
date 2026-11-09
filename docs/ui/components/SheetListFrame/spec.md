# SheetListFrame — component spec

Trace: D52-H2 (owner 09.11, #9872).

The one wrapper for a sheet or a panel that holds a list: **«шапка + прокручуваний список»**. The `Head` slot — the title, the sub line, the search field — is `position: sticky` to the top of the sheet's scroll, in the sheet's own top tone (`--sheet-top`), and bleeds over the sheet's side padding; the `ChildContent` slot — the list and its empty and loading states — scrolls under it. A thin `--line` appears under the head while the list is scrolled (a scroll-driven animation; a browser without it never shows the line). There is **one scroll** — the sheet's own (`.fsh-sheet`, or `.fmd-detail` for a card of `FlowMasterDetail`); a second scrolling box between the head and that scroll would be its nearest scroller and the head would never stick (`LeaderDetailFrame` drops its own `overflow` below 768 px for this reason). With the keyboard open the sheet shrinks and the head stays in view (K5c).

Used by: `LeaderInviteSheet` («Запросити викладача»), `CrossFeedResultsSheet`, `InviteClassSheet`. A row of such a list does not grow with its data: a long list of a person's disciplines is one line with «…» and «+N».
