# SheetListFrame — component spec

Trace: D52-H2 (owner 09.11, #9872).

The one wrapper for a sheet or a panel that holds a list: **«шапка + прокручуваний список»**. The `Head` slot — the title, the sub line, the search field — is `position: sticky` to the top of the sheet's scroll, in the sheet's own top tone (`--sheet-top`), and bleeds over the sheet's side padding; the `ChildContent` slot — the list and its empty and loading states — scrolls under it. A thin `--line` appears under the head while the list is scrolled (a scroll-driven animation; a browser without it never shows the line). There is **one scroll** — the sheet's own (`.fsh-sheet`, or `.fmd-detail` for a card of `FlowMasterDetail`); a second scrolling box between the head and that scroll would be its nearest scroller and the head would never stick (`LeaderDetailFrame` drops its own `overflow` below 768 px for this reason). With the keyboard open the sheet shrinks and the head stays in view (K5c).

Used by: `LeaderInviteSheet` («Запросити викладача»), `CrossFeedResultsSheet`, `InviteClassSheet`. A row of such a list does not grow with its data: a long list of a person's disciplines is one line with «…» and «+N».

## Census of sheets with lists (#9872, measured 2026-11-09)

Why a sheet needs the frame: `FlowSheetPanel.razor.css` makes the sheet itself the scroller (`overflow-y: auto`), so any head that is not sticky leaves with the list.

| Sheet | The list | Search | State |
|---|---|---|---|
| `CrossFeedResultsSheet`, `LeaderInviteSheet`, `InviteClassSheet` | results, teachers to invite, classes | yes / yes / no | on the frame (layer 1) |
| `OptionPicker` (sheet mode) | any option list over the inline limit; every multi-select picker inherits it | yes | on the frame (layer 3) |
| `EnrolPlanSheet`, `EventWizardChoiceSheet` | learning plans; organizers and instructors | no | on the frame (layer 3) |
| `PractitionerDirectoryPage` («Усі зручності») | amenity groups | yes | on the frame (layer 4); sets `--sticky-pad-top` for its own 16px padding |
| `LeaderRemoveSheet` (replacement picker) | instructors who can take the classes | no | rows capped; the frame waits for K6f (#9923, #9927) because it renders in `LeaderDetailFrame` |
| `BecomeTeacherSheet` → `DisciplineMultiSelect` | disciplines | yes | nothing to change: Cloud and Inline mode render pills / rows in an unbounded panel (`.dms-panel--inline { max-height: none }`), so there is no second scroll; the 320px scroller is the Dropdown popover, by design |
| `Studio{Teachers,Plans,Halls,Schedule,Conditions}Sheet` on `/s/{slug}` | the studio's lists | no | not a `FlowSheet`: `StudioSheetFrame` is an SSR frame (`.shs`, its own gradient face, script-driven open/close). Its head (handle, title, space line) scrolls with the list; tracked as its own issue, after the K6f surface work |
| `AddStudentSheet`, `RecordPaymentSheet`, `JoinWaitlistSheet`, `LauncherSheet` | pending invitations; a client picker; the menu | partly | forms or a menu, not data lists — left |
| fixed short lists (`FindHallPage`, `BookHallSheet`, `FlowTimeField`, `FlowParticipants`, `TeacherDisciplinesBoard` chips, `MyTeachersSettingsBody` switches) | five suggestions, chips, wheels | — | left |

Rows: one line, the first items and `+N` (`ListCaption.Capped`). Capped: the invite caption, the «Викладачі» rows, the replacement picker, the `BecomeTeacherSheet` summary, the favourites' meta on the feed, the directory teacher card line (four, then `+N`). Detail cards (`LeaderSheet`, `LeaderRequestSheet`, `CollaborationSheet`) keep the whole list — that is where the full list lives. The family lines of the discipline boards are the boards' own drawn element (direction → families), not a row of data, and are left as drawn.
