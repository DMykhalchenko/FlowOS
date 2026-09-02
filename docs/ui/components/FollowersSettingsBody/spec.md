# FollowersSettingsBody — spec

| field | value |
|---|---|
| **Type** | `FollowersSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/FollowersSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a (`AssistRow` — the shared row law; here an inline-action settings row, trailing `FlowButton` toggling between block/unblock) · §4a (settings — no page-level primary action, no dock, each row acts on itself) |
| **Page canon** | Rendered inside both `/practitioner/settings` and `/me/settings` (`Practitioner/SettingsPage.razor`, `Student/SettingsPage.razor`) — a shared body like `SecuritySettingsBody`, because a follower can be blocked by whichever kind of actor is followed, not only one role |
| **Vocabulary** | Settings *(drum-cell body — the «Підписники» category detail)* |
| **Эталон** | TRC-FOLLOW-001 §4 |
| **Primitives** | `AssistRow` (§6a) · `FlowButton` (`FlowButtonStyle.Destructive` when offering to block, `FlowButtonStyle.Secondary` when offering to unblock) |
| **Related** | `ClientRelationshipsSettingsBody.razor` (the direct structural precedent — a private, self-only list ring category with a per-row inline-saving action, no dock) · `FollowBlock` aggregate (`FlowOS.Modules.Relationships.Domain.Aggregates`) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Issue** | #4907 · parent Epic #4538 (Privacy & data-portability compliance) |
| **Status** | shipped — read + per-follower block/unblock. No canon existed for this surface before this task (the DoD's own "канон... сьогодні його немає" item) |

## Purpose

The followed actor's own safety-valve surface over `FollowBlock` (TRC-FOLLOW-001 §4): a list of every
actor who follows me, with a per-row control to block or unblock them. `BlockFollowerHandler` and
`UnblockFollowerHandler` existed with **no caller anywhere in `src/Web/`** before this task (tracked as
orphans under #2559) — this body is the first and only caller, together with the new `GetFollowersQuery`
(the reverse of `GetFollowedActorsQuery`, which also did not exist before this task).

Reached at `/me/settings?active=followers` or `/practitioner/settings?active=followers`, a category in
the Settings ring (§5a: a ring of tabs, line-rows below, no dock — each row acts on itself).

## What blocking means today — measured, not assumed

Carried verbatim from the domain-designer's 2026-09-01 measurement on #4907, because the surface must
not silently claim more than the domain does:

> «Заблокувати підписника» сьогодні означає рівно одне: блокуючий зникає зі стрічки заблокованого — з
> «Актуальне» та «Обране» — через єдиний фільтр у `GetFollowedActorsAsync`. Це **не** забороняє підписку
> (закрито цим же завданням — див. нижче), **не** розриває наявну, **не** змінює стан кнопки «підписаний»,
> **не** ховає блокуючого у пошуку і **не** впливає на жодну доставку. Поверхня, що робить більше за це,
> змінює домен і потребує окремого рішення.

One correction to that measurement, made by this task rather than left standing: `FollowActorHandler`
did **not** refuse a follow from an already-blocked actor before this task — the DoD line "заблокований
не може підписатися знову" was aspirational, not true. `FollowActorHandler.HandleAsync` now checks
`FindFollowBlockAsync(followedId, followerId)` and refuses with `follow.blocked` before opening a new
`FollowEdge`. This is a genuine, narrow domain change (not a UI-layer workaround) — the refusal lives in
the same handler the UI already calls to follow, so a blocked actor sees the ordinary follow action fail
everywhere it's offered, not only on this settings surface.

Two things this surface still does **not** do, unchanged by this task: the blocked actor is not told
they were blocked (`FollowBlockEstablished` has no consumer), and blocking does not hide me from the
blocked actor's Discovery/search results.

## Archetype call — Settings, not Feed

Per-touch canon check (AGENTS.md, `frontend-ux` skill): a management list of a bounded, self-owned set
(who follows me) with one inline-saving action per row is the same shape §4a defines for Settings, and
the same shape `ClientRelationshipsSettingsBody` already uses for an analogous "list of people I have a
relationship with, one action per row" surface. It is not a projection of recent domain events into a
scrolling "зараз" drum, so it is not folded into Стрічка.

## Domain grounding (do not invent entities)

- Read: `GetFollowersHandler.HandleAsync(GetFollowersQuery(FollowedId))` (new, mirrors
  `GetFollowedActorsQuery`) → `IReadOnlyList<PlatformActorId>`, then `IEdgeRepository.GetBlockedByActorAsync`
  (new) to mark which are already blocked. Deliberately **unfiltered** by block — unlike
  `GetFollowedActorsAsync`, this list must still show an already-blocked follower so the row can offer
  Unblock.
- Write: `BlockFollowerHandler`/`UnblockFollowerHandler` (`BlockFollowerCommand`/`UnblockFollowerCommand`),
  both idempotent — blocking an already-blocked actor and unblocking a not-blocked one are no-ops, so the
  row never needs to distrust its own optimistic state on a retry.
- `FollowerRowDto(ActorId, DisplayName, AvatarUrl, IsBlocked)` (`FlowOS.Web.Student.FollowClient`) — the
  Web-layer projection this body renders; `DisplayName` resolves through the follower's Student profile
  first (following is a student-side action today), Practitioner profile as fallback.
- Both handlers were already registered (`RelationshipsInfrastructureExtensions.cs`); this task adds the
  Web-layer caller (`IFollowClient.GetFollowersAsync`/`SetFollowerBlockedAsync`, ADR-0014 scope-isolated,
  mirroring the rest of `FollowClient`) — no new module or repository interface.

## Row content (DoD)

Each row is an `AssistRow` with `Icon="clients"` (same leading icon as the structural precedent — a row
of people, not a single domain concept):

- **Title** — `DisplayName`, or a muted fallback label when it resolves empty (an actor with neither a
  Student nor a Practitioner profile — an edge case, not expected in practice today).
- **Trailing** — a `FlowButton`: `Localizer["Followers.Block"]` (`FlowButtonStyle.Destructive`) for a
  follower not yet blocked, `Localizer["Followers.Unblock"]` (`FlowButtonStyle.Secondary`) for one already
  blocked. Disabled while its own row's action is in flight (a `HashSet<PlatformActorId>` of in-flight
  follower ids), so one row's save never disables its neighbours — same shape as
  `ClientRelationshipsSettingsBody`'s `_saving` set.

## States

| State | Shown |
|---|---|
| **Loading** | `aria-busy` text line, `Followers.Loading` — consistent with `ClientRelationshipsSettingsBody`'s own loading idiom |
| **Empty** | `Followers.EmptyTitle` + `Followers.EmptyHint` — states that nobody follows me yet, not "no data" |
| **Populated** | the `AssistRow` list above, blocked and not-blocked rows interleaved in follow order (no re-sorting a blocked row to the top or bottom — sorting by block state was considered and rejected: it would make the list reorder under the person's hand right after they click Block) |
| **Action error** | an inline `role="alert"` message above the list; the row's block state is not optimistically flipped — it only updates after the command succeeds, matching `ClientRelationshipsSettingsBody`'s toggle-error shape |

No dock, no page-level primary action (§4a) — each row's button is the entire interaction surface.

## Not built in this task

- Telling the blocked actor they were blocked (`FollowBlockEstablished` has no consumer; a silent block
  vs. an explicit notice is a product decision the domain measurement above explicitly leaves open).
- Hiding the blocker from the blocked actor's Discovery/search results (measured absent; a separate
  domain decision, not a gap this task's DoD asks it to close).
- Sorting, filtering, or paging the follower list (no DoD requirement; `GetFollowersAsync` returns the
  full set, matching `GetFollowedActorsAsync`'s own unpaged shape).
