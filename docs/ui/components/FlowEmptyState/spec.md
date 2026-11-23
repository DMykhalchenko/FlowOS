# FlowEmptyState — spec

> **D29 (DEC-286, owner 2026-10-13):** the component gets `Title` and `Steps` (2–3 numbered ways); the action stays one; used on pages and tabs, not in feed cells.

| field | value |
|---|---|
| **Type** | `FlowEmptyState` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowEmptyState.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4 «Empty state» (line-icon empty tier + message + the one relevant action) · §0/§6a (a feed keeps its assist-row law — see Discrepancies) |
| **Mockup** | the plain variant (circle + message + action): none — it draws the §4 shape directly. The **titled** variant (D29-E1): the ratified boards [`MyStudentsEmpty`](../../redesign/canvas/MyStudentsEmpty.html) and [`MyTeachersEmpty`](../../redesign/canvas/MyTeachersEmpty.html) (PR #9418), and [`OverviewEmpty`](../../redesign/canvas/OverviewEmpty.html) — read through `docs/ui/redesign/board-index.md`; a board is the only visual source, so there is no `mockup.html` for it |
| **Status** | spec-done (#2900 — the first component to make §4's «line-icon (empty tier)» clause real; every prior empty state was text-only); the titled variant: #7507 (DEC-286 item 1, D29-K10) |

## What it is

**The one empty state, everywhere a page/settings/detail surface has nothing to show.** §4's law made a component: a crest-tier line-icon, a message, and **the one relevant action** — composed as a single centred block that OWNS the vertical fill, so a surface never shows a lone message stranded in the top third over a void (the host «Оплати» blank-void, #2900). Before this, every surface reinvented it as text-only markup (`.fd-empty`, `.me-empty`, `.mn-empty`, `.ns-empty`, `.cal-empty`), none carrying the §4 line-icon.

An empty state is **not a failure** — it is the honest "nothing here yet, here is the one thing to do about it". For a failure, use [`FlowErrorState`](../FlowErrorState/spec.md).

## API

| parameter | type | notes |
|---|---|---|
| `Icon` | `string` | FlowIcon name drawn inside the dashed circle (26) when no `Sign` is given. Default `info`. |
| `Sign` | `string?` | The circle's sign as text — «✓» (nothing left to do, no action), «+» (a list the person can fill). D16-E5, boards `InboxEmpty` / `SpaceEmpty`. |
| `Title` | `string?` | **D29-E1 (#7507).** The empty state's heading — «Учнів ще немає», not «нічого немає»: what is empty, in the serif. When set, the **titled variant** is drawn (see States) and `Icon` / `Sign` are not. Null → the plain variant, as before. |
| `Message` | `string` *(required)* | The one-line honest statement of what is empty (plain variant), or the one line of explanation under the `Title` (titled variant). |
| `Steps` | `IReadOnlyList<string>?` | **D29-E1 (#7507).** The 2–3 numbered ways the list fills up, in the order given. Drawn only in the titled variant (no `Title` → ignored; there is nowhere for them to stand in the circle layout). The caller gives 2–3; the component draws what it is given and does not cut or pad. |
| `ActionText` | `string?` | The one relevant action's label. When null, no action renders (a truly action-less empty — rare; §4 wants an action). |
| `ActionHref` | `string?` | If set, the action is a link (navigation). |
| `OnAction` | `EventCallback` | If set (and no `ActionHref`), the action is a button. |
| `Compact` | `bool` | Drops the page-level vertical fill (40vh) for inline/settings contexts — a settings section's empty is small, not a full-viewport void. Default false (page-level). |

## States

The component IS a state (the empty one). Two variants, chosen by `Title`:

- **Plain** (no `Title`): dashed circle with a sign (D16-E5) → message → at most one action (link or button, take-coloured primary), centred and owning the vertical fill.
- **Titled** (`Title` set, D29-E1; boards `MyStudentsEmpty`, `MyTeachersEmpty`): left-aligned, top-anchored, no circle, **in this order** — `Title` (serif, 26 px) → `Message` (15 px, one line of explanation) → `Steps` (a numbered list: a hairline above the list, each row a 24 px numbered ring in the take colour beside the text, a hairline under each row) → the one action as the take **pill** (44 px, `--take-pill-bg` / `--take-pill-line`, label in `--take-ink`). It does not fill the viewport (the page above it is not centred); `Compact` changes nothing in it.

Either variant has **at most one action** — no second action, §4 «the ONE relevant action»; «Повідомлення» draws none (D29-K11, an accepted exception).

## Discrepancies

- **The titled variant is for pages and tabs, never for a cell of the feed** (D29-K12): there an empty feed continues its assist rows (§0/§6a). The only feed-side use of the component stays the payments cell below, and it uses the plain variant.
- **Not for inside a feed drum.** §0/§6a forbid a centred blank block inside the feed — an empty feed continues its **assist rows** (`AssistRow`/`FlowFeedAssist`), so an empty and a full feed look identical. `FlowEmptyState` is for **page / settings / detail** surfaces (notifications page, calendar no-context, settings bodies, error boundary). The **host «Оплати» feed cell** is the documented exception: payments is explicitly carved out of the assist-barrel law (FeedPage payments branch), so it renders `FlowEmptyState` rather than an assist row — this is a canon-sanctioned exception, not a violation of §6a.
