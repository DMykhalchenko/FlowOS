# StudentDetail — spec

| field | value |
|---|---|
| **Type** | `StudentDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/StudentDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · **StudentDetail** · [`SpaceDetail`](../SpaceDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) |
| **Vocabulary** | FeedItem (expanded) — relationship kind |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — shipped (#2417, the first slice of #2416; canon written #2441) |

The **expanded view of one new student** — the drill-in of Стрічка's «Нові учні» cell (`pages/me/feed`, teacher facet). Before #2417 this group rendered hand-rolled `fd-ns-*` cards with an inline «Привітати» button; folding it onto the standard row law made the greeting a **dock action on an item-open sheet**, like every other group's next-move.

FOCUS = **the person** (the student's name), matching `EventDetail`'s own hero exactly.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Student` | `NewStudentFeedItem` | — | **EditorRequired.** The full feed row. No fetch: the loaded item already carries everything shown here (there is no query to re-fetch a single relationship by id). |
| `IsWelcomed` | `bool` | `false` | Whether this student has already been greeted — decides whether the dock offers «Привітати». |
| `OnGreet` | `EventCallback` | no-op | Raised by the dock's «Привітати» key; the feed marks the student welcomed. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key; the feed clears its selection. |

Actions are **not** parameters — they morph the nav-dock via `ShellDockState` (`Enter()` when the selected student changes, `Exit()` on dispose).

## Content

- **Hero** — `PrimaryDiscipline` as the ctx eyebrow (omitted when the student has none); the **student's display name as the serif focus**; sub-line = «Привітано» when already greeted, otherwise the relative join date (`RelativeDateFormatter.RelativeDay`, e.g. «сьогодні» / «3 дні тому»).
- **No avatar image** — text-only hero, the same precedent `EventDetail` sets. No rows below the hero: a relationship has no line-facts to list.

## States

There is no loading or error state — the item is fully known from the feed row (family law, §6b).

| State | Dock |
|---|---|
| Not yet greeted | «Назад» + **«Привітати»** (`check`, primary) |
| Already greeted (opened from the welcomed-history bucket) | «Назад» only |

«Привітати» invokes `OnGreet` and then `OnClose` — greeting is terminal for this sheet, so it hands straight back to the feed. A key never acts on state that no longer applies: the greet key is **absent**, not disabled, once the student is welcomed.

## Behaviour notes

- **`Title` is intentionally empty** on `NewStudentFeedItem` (#2417). `FlowCard` already renders the name as its essence line (`InstructorName`); a non-empty `Title` would repeat it as a practice-name row. `FlowCard`'s aria-label reads its computed essence rather than raw `Title` for the same reason.
- The **two-bucket IA** of the feed group (new students, and a collapsed «welcomed» history disclosure below) belongs to the page, not this component — see `pages/me/feed/spec.md`.

## Discrepancies / backlog

- **Welcomed state is not persisted.** `FeedPage.WelcomeStudent` only adds to an in-memory `HashSet<Guid>`; a refresh (or a group switch and back) loses the greeting and the student reappears in the "new" bucket. Pre-dates #2417 and is tracked in the feed page spec's own Discrepancies section — not this component's bug (it renders whatever `IsWelcomed` it is handed), but the reason the "already greeted" dock state is rarely seen in practice.
- **«Привітати» does not yet send anything.** It is a local mark, not a message to the student — the greeting channel (notification / Telegram) is not wired. The dock key is honest about what it does today; when a real greeting exists, this spec and the key's confirmation state must be revisited together.
