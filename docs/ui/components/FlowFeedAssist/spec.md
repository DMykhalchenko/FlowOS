# FlowFeedAssist — spec

| field | value |
|---|---|
| **Type** | `FlowFeedAssist` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedAssist.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — flow-feed groups (empty state + tail) · TRC-FEED-PROJECTION-001 · TRC-IA-NAV-001 |
| **Vocabulary** | *(feed assist)* |
| **Board** | `canvas/Actual.html`, `canvas/DeskActual.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **retired** — D52-K9 (owner 06.11, #9655): the assist cards of an empty cell are page actions (round keys in the head, rows of «Дії»), the empty state is one neutral phrase; the component was deleted |

The role-contextual **action barrel** that replaces a blank empty state (§6a). Assist cards **look like ordinary feed-items** (same [`FlowFeedItem`](../FlowFeedItem/spec.md) shape/perspective); each carries a **short goal + the reason for assisting** in its own text. Cards recede **upward** in the same drum, the focused/active card **lowest (front, thumb zone)**. Navigation is always toward a **named destination** (never «← Назад», TRC-IA-NAV-001). The feed is **finite**: its tail is always the «в календар» [terminus](../FlowFeedTerminus/spec.md), so the assist barrel is an **empty-state only** surface — there is no end-of-feed assist (#1955).

## API

Reflects the shipped `FlowFeedAssist.razor`.

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `InlineLinkText` / `InlineLinkHref` | `string?` | — | The refine-link (e.g. «Змінити дисципліни»). |
| `Cards` | `IReadOnlyList<FeedAssistCardView>` | `[]` *(EditorRequired)* | The suggested-action planes (each an assist feed-item). |
| `IsEndOfFeed` | `bool` | `false` | Component API mode flag (one focused card → detail sheet) vs empty (full barrel that navigates). **In production the feed is finite — the tail is always the «в календар» terminus, never an assist; no caller renders this mode (#1955).** |

No headline/sub-headline block: assist **cards carry their own context/goal text** (§6a). The former `Headline` / `SubHeadline` / `Disciplines` message-block API was retired (#1955).

EventCallbacks: none (cards are `<a href>` in empty mode, `<button>` opening a detail sheet in end-of-feed mode). Slots: none — content is data-driven.

## Behaviour (§6a)

- **Empty → full barrel** of assist cards (each `<a>` navigates to its `Href`). The feed is finite, so there is **no end-of-feed assist** — the tail is the «в календар» terminus (#1955). (The `IsEndOfFeed` one-focused-card / detail-sheet mode remains part of the component API but has no production caller.)
- **Active action lowest** (front, thumb zone); others recede upward — nothing below the active (canon §0 law 3).
- Perspective on the cards follows the ratified feed law (scale + fade, no distortion) — shares the drum with `FlowFeedItem`.
- Every card is a **forward destination**.
- **Content mapping is not in this component** — `RoleBasedFeedAssistProvider` (pure, no I/O) is the one `(role, feedGroup, context) → assist set` table; FeedPage resolves the keys and passes them in.

## Feed × Assist catalog (redefined — intention-aligned)

**Principle (product-owner approved).** Each intention-feed's assist buttons help the actor **act on that feed's intention, nothing else**. **Role-expansion buttons are dropped** — becoming a teacher/host is an *onboarding/activate* concern, not part of the participation intention. Empty is the **only** assist context: the feed is finite, so its tail is always the «в календар» terminus, never an assist (#1955).

| Feed (owner · intention) | Empty barrel | End-of-feed tail | Dropped from current code |
|---|---|---|---|
| `actual` (Student · **participate**) | «Знайти заняття» → *discover* **(PRIMARY, front/thumb-zone)** · «Стежити за викладачем» → *follow* **(BUILT — follow/subscribe shipped for teacher + studio; the Favorites feed rides on it, #2412)** · refine-link «Змінити дисципліни» | «в календар» terminus only — no assist | «Стати простором» / «Стати вчителем» (role-expansion → belongs to onboarding/activate) |
| `schedule` (Teacher · **conduct a class**) | «Створити заняття» **(PRIMARY)** · «Приєднатись до студії» | «в календар» terminus only — no assist | «Профіль» (setup, not an intention-act) |
| `studio` (Host · **organize an event**) | «Створити подію» **(PRIMARY)** · «Запросити викладача» | «в календар» terminus only — no assist | — |
| `new-students` (Host · **relationship**) | «Перейти в CRM» | **none** — the item action is «Привітати» (greet); its own greet UI | — |
| `bookings` (Teacher facet) | «Створити заняття» + «Створити заняття без студії» — the same pair as `schedule`; a tenant holder sees the studio card only, a tenant-less teacher the venue-less one (#6647). Not «Нове бронювання»: `/admin/bookings/new` books into the viewer's studio | terminus only | — |
| `bookings` (Host facet) | none — its own «Нове бронювання» `AssistRow` is the create trigger | terminus only | — |
| `crm-reminders` | *to be defined when the feed is built* (ratified-unbuilt) | terminus only | — |
| `payments` | **built** (`FeedGroupPolicy`, #2326) — assist set to be documented | terminus only | — |

**Notes**
- End-of-feed is **terminus-only** across every feed (#1955): `RoleBasedFeedAssistProvider.EndOfFeed` returns `null` for all `(role, group)`.
- The `new-students` feed renders its own greet UI in FeedPage (`WelcomeStudent`).
- «Стежити за викладачем» (follow/subscribe) is **built** (teacher + studio; the Favorites feed rides on it, #2412) — the old "pending #1949" note was stale (#2460).

## States

`empty` (full barrel, cards navigate) · `end-of-feed` (one focused card → detail sheet) · card `hover`/`focus-visible` (canon §1). Detail sheet: scrim + bottom-sheet (`role="dialog"`, `aria-modal`) with context/title/detail + a single forward CTA. No card fill (lines + tone + perspective only).

## Accessibility

- Empty cards are real `<a href>`; end-of-feed cards are `<button aria-haspopup="dialog" aria-expanded>`; the sheet is `role="dialog" aria-modal="true"` with an `aria-label`. Hit-areas ≥ 44px (canon §1).
- The lead icon uses the `s-crest` utility (thin `currentColor` ring, no fill). Colour is decorative; every action has text. Focus-visible take outline.
- `prefers-reduced-motion` → barrel flattens (static fade).

## Composition

- **Composes:** assist feed-items (`FlowFeedItem`-shaped tonal planes), `FlowIcon` (`s-crest` lead), the detail bottom-sheet.
- **Composed by:** the **FeedPage drum** (`Components/Pages/Student/FeedPage.razor`) — as the **empty-feed state only**; the finite feed's tail is [`FlowFeedTerminus`](../FlowFeedTerminus/spec.md), not an assist (#1955). **Not** composed by `FlowFeed<TItem>` — that host was **removed (#1944)**.

## Discrepancies / backlog

- **Headline / SubHeadline block retired (#1955).** Canon §6a says assist cards **carry their own text — no separate headline block above**. The former `Headline` / `SubHeadline` / `Disciplines` message-block API (and the «В вашій стрічці тихо» block it rendered) has been removed; cards now stand on their own.
- **End-of-feed is terminus-only (#1955).** The feed is finite, so its tail is always the «в календар» terminus — no assist card renders at end-of-feed. `RoleBasedFeedAssistProvider.EndOfFeed` returns `null` for every feed; `IsEndOfFeed` remains a component API mode but has no production caller.
- **Provider aligned to the redefined catalog (#1886)** — the dropped role-expansion / setup buttons (`StudentBecomeHost`, `StudentBecomeTeacher`, `PractitionerProfile`) are gone; only the intention-aligned cards remain.
- ~~**«Стежити за викладачем» (follow/subscribe)** is planned, not built — pending #1949.~~ **RESOLVED** — follow/subscribe shipped for **teacher and studio** (`Components/Pages/Public/EventDetail.razor:18,48-52,74` → `Student/FollowClient.cs`), and a whole **Favorites** feed is now built on it (`Feed/FeedGroupPolicy.cs:31`, #2412) (canon-rot sweep #2460).
- **Sparse-fill context is open** — how a barely-populated feed fills the column height so it reads like a full feed. Proposal: **non-focusable filler cards AFTER the real terminus**. Tracked in #1943.
- **`FlowFeed<TItem>` host removed (#1944)** — the assist barrel is placed by the FeedPage drum; older "composed by FlowFeed" text is corrected here.
- One **ratified-but-unbuilt** feed (`crm-reminders`) will define its own assist buttons when built. (#1886) *(narrowed, canon-rot sweep #2460: `payments` **is built** — `Feed/FeedGroupPolicy.cs:14,53-54`, #2326; `bookings` is built and carries the Teacher-facet set above, #6647.)*
- Related: #1886 (feed system) · #1943 (sparse-fill).

## Cards carry no caption (#7162)

A card is an `AssistRow` titled by the act; `FeedAssistCard`/`FeedAssistCardView` have no detail field and the `FeedAssist.*Detail` keys are deleted (component-canon §4b, `AssistRow/spec.md` → *Detail: a fact, not a caption*). A cell that already renders the «Додати подію» row drops the provider's create cards (one act, one row).
