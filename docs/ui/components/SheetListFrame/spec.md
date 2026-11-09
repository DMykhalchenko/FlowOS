# SheetListFrame — component spec

Trace: D52-H2 (owner 09.11, #9872).

The one wrapper for a sheet or a panel that holds a list: **«шапка + прокручуваний список»**. The `Head` slot — the title, the sub line, the search field — is `position: sticky` to the top of the sheet's scroll, in the sheet's own top tone (`--sheet-top`), and bleeds over the sheet's side padding; the `ChildContent` slot — the list and its empty and loading states — scrolls under it. A thin `--line` appears under the head while the list is scrolled (a scroll-driven animation; a browser without it never shows the line). There is **one scroll** — the sheet's own (`.fsh-sheet`, or `.fmd-detail` for a card of `FlowMasterDetail`); a second scrolling box between the head and that scroll would be its nearest scroller and the head would never stick (`LeaderDetailFrame` drops its own `overflow` below 768 px for this reason). With the keyboard open the sheet shrinks and the head stays in view (K5c).

Used by: `LeaderInviteSheet` («Запросити викладача»), `CrossFeedResultsSheet`, `InviteClassSheet`. A row of such a list does not grow with its data: a long list of a person's disciplines is one line with «…» and «+N».

## Census of sheets with lists (#9872, measured 2026-11-09)

Why a sheet needs the frame: `FlowSheetPanel.razor.css` makes the sheet itself the scroller (`overflow-y: auto`), so any head that is not sticky leaves with the list.

| Sheet | The list | Search | Verdict |
|---|---|---|---|
| `CrossFeedResultsSheet`, `LeaderInviteSheet`, `InviteClassSheet` | results, teachers to invite, classes | yes / yes / no | on the frame (layer 1) |
| `EnrolPlanSheet` | learning plans | no | adopt — layer 3 |
| `EventWizardChoiceSheet` | organizers and instructors | no | adopt — layer 3 |
| `OptionPicker` (sheet mode) | any option list over the inline limit; every multi-select picker inherits it | yes | adopt — layer 3, highest reach |
| `PractitionerDirectoryPage` («усі умови») | amenity groups | yes | adopt — layer 3 |
| `LeaderRemoveSheet` (replacement picker) | instructors who can take the classes | no | adopt after K6f (#9906) settles the sheet-head surface; its rows are capped now |
| `BecomeTeacherSheet` → `DisciplineMultiSelect` | disciplines | yes | one scroll, not two: the nested `.dms-rows` scroll goes — layer 3 |
| `Studio{Teachers,Plans,Halls,Schedule,Conditions}Sheet` on `/s/{slug}` | the studio's lists | no | separate SSR frame (`StudioSheetFrame`), its surface differs — layer 3 decides |
| `AddStudentSheet`, `RecordPaymentSheet`, `JoinWaitlistSheet`, `LauncherSheet` | pending invitations; a client picker; the menu | partly | forms or a menu, not data lists — recorded, left |
| fixed short lists (`FindHallPage`, `BookHallSheet`, `FlowTimeField`, `FlowParticipants`, `TeacherDisciplinesBoard` chips, `MyTeachersSettingsBody` switches) | five suggestions, chips, wheels | — | left |

Rows: one line, the first two items and `+N` (`ListCaption.Capped`). Done in this layer: the invite rows, `LeaderRemoveSheet` replacement picker, the «Викладачі» rows. Detail cards (`LeaderSheet`, `LeaderRequestSheet`, `CollaborationSheet`) keep the whole list — that is where the full list lives. Still to cap, layer 3: `BecomeTeacherSheet` summary, `FeedPage` favourite meta, `PractitionerDirectoryPage` card line (capped at four without a count), `SpaceDisciplinesBoard` and `TeacherDisciplinesBoard` family lines.
