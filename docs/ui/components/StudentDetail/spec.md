# StudentDetail — spec

| field | value |
|---|---|
| **Type** | `StudentDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/StudentDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · **StudentDetail** · [`SpaceDetail`](../SpaceDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) |
| **Vocabulary** | FeedItem (expanded) — relationship kind |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — shipped (#2417, the first slice of #2416; canon written #2441); Sever key added #4953; edge-fact rows #6493 |

The **expanded view of one new student** — the drill-in of Стрічка's «Учні» cell (`pages/me/feed`, teacher facet). Before #2417 this group rendered hand-rolled `fd-ns-*` cards with an inline «Привітати» button; folding it onto the standard row law made the greeting a **dock action on an item-open sheet**, like every other group's next-move.

FOCUS = **the person** (the student's name), matching `EventDetail`'s own hero exactly.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Student` | `NewStudentFeedItem` | — | **EditorRequired.** The full feed row (name, discipline, `EstablishedAt`, `ChannelOpen` — #6493). No fetch: the loaded item already carries everything shown here (there is no query to re-fetch a single relationship by id). |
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
- **Deliberately not here** — a student's contacts (ruled in DEC-153, #6548: shown only while `ChannelOpen`, only what the student consented to disclose, every read audited on a platform-scoped record; not built yet, so no `tel:`/`mailto:` glyphs render today) and history with this teacher (needs a Booking query, #6547). A relationship's line-facts were «none» in #2417 only because the edge carried nothing; it carries two, and the sheet shows exactly those two.

## States

No loading or error state for the **hero** — the item is fully known from the feed row (family law, §6b). Sever (#4953) is the one action here with real server work, so it carries its own busy/notice pair (mirrors `EventDetail`'s «Скасувати»): the dock keys disable for the round-trip, and a failure (e.g. `relationships.edge_not_found` — the edge vanished under a concurrent Sever) renders an inline notice rather than throwing.

| State | Dock |
|---|---|
| Not yet greeted | «Назад» + **«Привітати»** (`check`, primary) + **«Прибрати»** (`remove`, danger) |
| Already greeted (opened from the welcomed-history bucket) | «Назад» + **«Прибрати»** (`remove`, danger) |

«Привітати» invokes `OnGreet` and then `OnClose` — greeting is terminal for this sheet, so it hands straight back to the feed. A key never acts on state that no longer applies: the greet key is **absent**, not disabled, once the student is welcomed.

**«Прибрати» is offered in BOTH states, unlike «Привітати»** — `TeacherStudentEdge.Sever()` carries no refusal guard once the edge exists (and it always does here: the row is loaded from a real edge), so severing is not gated on welcome status. It never shares a glyph with the keys beside it (`check`/`back-arrow`) — a destructive key takes its own glyph (component-canon §6b), matching `EventDetail`'s «Скасувати» precedent.

## Behaviour notes

- **`Title` is intentionally empty** on `NewStudentFeedItem` (#2417). `FlowCard` already renders the name as its essence line (`InstructorName`); a non-empty `Title` would repeat it as a practice-name row. `FlowCard`'s aria-label reads its computed essence rather than raw `Title` for the same reason.
- The **two-bucket IA** of the feed group (new students, and a collapsed «welcomed» history disclosure below) belongs to the page, not this component — see `pages/me/feed/spec.md`.
- **«Прибрати» removes the row, unlike «Привітати»'s bucket move (#4953).** Greeting moves a row between the "new" and "welcomed" buckets; severing calls `ITeacherStudentEdgeClient.SeverAsync` and, on success, the feed drops the row entirely (`FeedPage.StudentSevered`) — a severed edge has nothing left to show in either bucket.

## Discrepancies / backlog

- **Welcomed state is not persisted.** `FeedPage.WelcomeStudent` only adds to an in-memory `HashSet<Guid>`; a refresh (or a group switch and back) loses the greeting and the student reappears in the "new" bucket. Pre-dates #2417 and is tracked in the feed page spec's own Discrepancies section — not this component's bug (it renders whatever `IsWelcomed` it is handed), but the reason the "already greeted" dock state is rarely seen in practice.
- **«Привітати» does not yet send anything.** It is a local mark, not a message to the student — the greeting channel (notification / Telegram) is not wired. The dock key is honest about what it does today; when a real greeting exists, this spec and the key's confirmation state must be revisited together.
