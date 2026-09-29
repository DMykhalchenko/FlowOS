# StudentDetail — spec

| field | value |
|---|---|
| **Type** | `StudentDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/StudentDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · **StudentDetail** · [`SpaceDetail`](../SpaceDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) |
| **Vocabulary** | FeedItem (expanded) — relationship kind |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — shipped (#2417, the first slice of #2416; canon written #2441); Sever key added #4953; edge-fact rows #6493; teacher-history list added #6547 |

The **expanded view of one new student** — the drill-in of Стрічка's «Учні» cell (`pages/me/feed`, teacher facet). Before #2417 this group rendered hand-rolled `fd-ns-*` cards with an inline «Привітати» button; folding it onto the standard row law made the greeting a **dock action on an item-open sheet**, like every other group's next-move.

FOCUS = **the person** (the student's name), matching `EventDetail`'s own hero exactly.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Student` | `NewStudentFeedItem` | — | **EditorRequired.** The full feed row (name, discipline, `EstablishedAt`, `ChannelOpen` — #6493). No fetch **for the hero and the two edge-fact rows**: the loaded item already carries everything they show. The teacher-history list below (#6547) is this component's own narrow exception to that — see *Content* and *Behaviour notes*. |
| `IsWelcomed` | `bool` | `false` | Whether this student has already been greeted — decides whether the dock offers «Привітати». |
| `TeacherId` | `PlatformActorId` | — | **EditorRequired** (#4953). The acting teacher — `SeverTeacherEdgeCommand(TeacherId, StudentId)`'s other half. |
| `OnGreet` | `EventCallback` | no-op | Raised by the dock's «Привітати» key; the feed marks the student welcomed. |
| `OnSever` | `EventCallback` | no-op | Raised by the dock's «Прибрати» key **after** the component's own `ITeacherStudentEdgeClient.SeverAsync` call succeeds (#4953) — the feed removes the row and clears the selection. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key; the feed clears its selection. |

Actions are **not** parameters — they morph the nav-dock via `ShellDockState` (`Enter()` when the selected student changes, `Exit()` on dispose).

## Content

- **Hero** — `PrimaryDiscipline` as the ctx eyebrow (omitted when the student has none); the **student's display name as the serif focus**; sub-line = «Привітано» when already greeted, otherwise the relative join date (`RelativeDateFormatter.RelativeDay`, e.g. «сьогодні» / «3 дні тому»).
- **No avatar image** — text-only hero, the same precedent `EventDetail` sets.
- **Edge-fact rows (#6493)** — the same `pd-row` line-row grammar as `PaymentDetail`'s record rows (label left, value right, hairline between, no card), reading only what the edge already carries — **no fetch**, so the «No fetch» contract above holds:
  - **Знайомі з** — `EstablishedAt` as an absolute date (`d MMM yyyy`, studio time). The hero sub-line already says how long ago; this row says exactly when. Always present.
  - **Канал** — `ChannelOpen` (`TeacherStudentEdge.IsChannelOpen`): **Відкрито** while the student has left the teacher's channel-right in place, **Закрито учнем** once the student revoked it (`RevokeChannel`, #5329). The row is the answer to «can I still write to this person» — the edge survives a revoke, so the student stays in the feed and without this row the two cases look identical. Always present.
  - Both rows render in **every** state (not greeted / greeted): they are facts of the relationship, not of the greeting.
- **Заняття разом — teacher-history list, auto-loaded (#6547)** — a read-only body region, no dock key, same shape as `EventDetail`'s «Присутні»/«Хто записався» roster (§6b "may also own a READ-ONLY detail… auto-loaded for its audience when the reveal need not cost a tap", #3111/#3298): every **Confirmed, past** booking between this student and `TeacherId` (a Cancelled booking never became a class the two of them shared — excluded), one [`ProfileEventRow`](../ProfileEventRow/spec.md) per booking. **`Focus="Studio"`** — both people in this sheet are already fixed (the viewing teacher, the loaded student), so the row's *varying* subject is the class/studio, not a person; `Title` = the studio name, `Context` = the class/slot title, `Detail` = date · time, `Completed="true"` (the default «Відвідано» label), `Href="/me/event/{SlotId}"` (#6364's shape) — each row navigates straight into that class's own `EventDetail` page. **Not a nested sheet** — a navigating row leaves this sheet for another surface and never opens one over it (§6b; the same family law `PaymentDetail`'s «За що», #6322, already applies). Sits after «Знайомі з»/«Канал», its own labeled region rather than a third `pd-row` — a list of rows is a different grammar from a single label/value line. **Zero is an explicit answer, not an omission** (`EventDetail`'s «Присутні · 0» precedent): the region always renders; while loading it shows a plain heading + a loading hint, and once resolved either the heading collapses into a count-bearing label («Заняття разом · N») above the list, or — when N=0 — the heading stays and a quiet «Ще не було спільних занять» line replaces the list. An edge can be established with no class taught yet, and that is real information, not a broken feature.
- **Deliberately not here** — a student's contacts (ruled in DEC-153, #6548: shown only while `ChannelOpen`, only what the student consented to disclose, every read audited on a platform-scoped record; not built yet, so no `tel:`/`mailto:` glyphs render today). A relationship's line-facts were «none» in #2417 only because the edge carried nothing; it carries two always-present facts plus the teacher-history list (#6547) now.

## States

No loading or error state for the **hero** — the item is fully known from the feed row (family law, §6b). Sever (#4953) is the one action here with real server work, so it carries its own busy/notice pair (mirrors `EventDetail`'s «Скасувати»): the dock keys disable for the round-trip, and a failure (e.g. `relationships.edge_not_found` — the edge vanished under a concurrent Sever) renders an inline notice rather than throwing.

| State | Dock |
|---|---|
| Not yet greeted | «Назад» + **«Привітати»** (`check`, primary) + **«Прибрати»** (`remove`, danger) |
| Already greeted (opened from the welcomed-history bucket) | «Назад» + **«Прибрати»** (`remove`, danger) |

«Привітати» invokes `OnGreet` and then `OnClose` — greeting is terminal for this sheet, so it hands straight back to the feed. A key never acts on state that no longer applies: the greet key is **absent**, not disabled, once the student is welcomed.

**«Прибрати» is offered in BOTH states, unlike «Привітати»** — `TeacherStudentEdge.Sever()` carries no refusal guard once the edge exists (and it always does here: the row is loaded from a real edge), so severing is not gated on welcome status. It never shares a glyph with the keys beside it (`check`/`back-arrow`) — a destructive key takes its own glyph (component-canon §6b), matching `EventDetail`'s «Скасувати» precedent.

## Behaviour notes

- **The teacher-history list breaks this component's own "no fetch" contract, on purpose (#6547) — the same shape `PaymentDetail`'s contact-reach carve-out took (#6142).** Everything else on this sheet is already on the loaded feed row; booking history is not, because no existing query returns "this teacher × this student" — `Booking` has no concept of "teacher" at all (it knows only `SlotId` + a tenant-scoped `BookingSubject`). It resolves through the Web-layer client that already does this cross-tenant join (`IStudentBookingClient.GetBookingHistoryWithTeacherAsync`, reusing the same `EnrichAsync` pipeline `GetBookingHistoryAsync`/`GetUpcomingBookingsAsync` already share), fetched once per open keyed by `(Student.StudentId, TeacherId)` — both already in scope as existing parameters, no new one needed. The reload guard checks **both** ids (not just `Student.StudentId`, unlike the dock's own pre-#6547 guard): a re-resolved acting `TeacherId` with the same student still selected must still refresh a region scoped to the pair. **No skeleton**: the hero and edge-fact rows render immediately from the feed row; the history region simply appears once resolved, the same auto-load-no-key shape as `EventDetail`'s own roster (#3298). **A failed fetch degrades the region, not the page**: the app has one `ErrorBoundary` around the whole page body (`MainLayout`), so an unhandled exception here would blank the entire feed, not just this sheet — the fetch is caught and the region falls back to a quiet refused state (`EventDetail`'s own `SignUpsRefused` precedent), matching the hero/edge-fact rows staying intact either way. **No additional audience gate is needed**: unlike `PaymentDetail`'s contact-reach row (which widens disclosure to a viewer not entitled by default, triggering a Compliance audit write), this sheet is only ever opened by the teacher named in its own `TeacherId` — the same trust tier already governing «Знайомі з»/«Канал» — so booking history carries no new audit obligation a teacher with an active edge doesn't already have (consistent with the DEC-153/#6548 ruling, which scoped its audit obligation to *contact* disclosure specifically, not to relationship/booking facts in general). **The fetch re-enriches the student's entire cross-tenant booking history and filters to one teacher in memory** rather than a teacher-scoped query — the same cost shape `GetBookingHistoryAsync`/`GetUpcomingBookingsAsync` already carry on every other surface that calls them; adding a narrower Booking-module query was considered and rejected (see *Content* above — no Booking-module change is needed for this task), so this is an accepted, pre-existing trade-off, not a regression introduced here.
- **`Title` is intentionally empty** on `NewStudentFeedItem` (#2417). `FlowCard` already renders the name as its essence line (`InstructorName`); a non-empty `Title` would repeat it as a practice-name row. `FlowCard`'s aria-label reads its computed essence rather than raw `Title` for the same reason.
- The **two-bucket IA** of the feed group (new students, and a collapsed «welcomed» history disclosure below) belongs to the page, not this component — see `pages/me/feed/spec.md`.
- **«Прибрати» removes the row, unlike «Привітати»'s bucket move (#4953).** Greeting moves a row between the "new" and "welcomed" buckets; severing calls `ITeacherStudentEdgeClient.SeverAsync` and, on success, the feed drops the row entirely (`FeedPage.StudentSevered`) — a severed edge has nothing left to show in either bucket.

## Discrepancies / backlog

- **Welcomed state is not persisted.** `FeedPage.WelcomeStudent` only adds to an in-memory `HashSet<Guid>`; a refresh (or a group switch and back) loses the greeting and the student reappears in the "new" bucket. Pre-dates #2417 and is tracked in the feed page spec's own Discrepancies section — not this component's bug (it renders whatever `IsWelcomed` it is handed), but the reason the "already greeted" dock state is rarely seen in practice.
- **«Привітати» does not yet send anything.** It is a local mark, not a message to the student — the greeting channel (notification / Telegram) is not wired. The dock key is honest about what it does today; when a real greeting exists, this spec and the key's confirmation state must be revisited together.
