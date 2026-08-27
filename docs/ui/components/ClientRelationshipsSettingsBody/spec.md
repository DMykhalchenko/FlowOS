# ClientRelationshipsSettingsBody — spec

| field | value |
|---|---|
| **Type** | `ClientRelationshipsSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/ClientRelationshipsSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a (`AssistRow` — the shared row law; here an inline-action / self-saving settings row, trailing `FlowCheckbox` replacing the default chevron) · §4a (settings — no page-level primary action, no dock, each row saves itself) |
| **Page canon** | Rendered inside `/practitioner/settings` (`Practitioner/SettingsPage.razor`), the practitioner Settings ring — see `docs/ui/sitemap.md`'s "Practitioner orphan-route resolutions" note for `clients` and `TrustLedgerSettingsBody`'s precedent (mirrored here) |
| **Vocabulary** | Settings *(drum-cell body — the «Клієнти» category detail)* |
| **Эталон** | TRC-PRACTITIONER-FIRST-001 |
| **Primitives** | `AssistRow` (§6a) · `FlowCheckbox` (#939) · `FlowIcon Name="clients"` |
| **Related** | `TrustLedgerSettingsBody.razor` (the direct structural precedent — private, self-only depth view, no standalone route) · `NotificationsSettingsBody.razor` (the per-row `FlowCheckbox` inline-toggle precedent) · DEC-097 (`docs/domain/decision-log.md`) — the domain decision this surface reads |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Issue** | #4577 · parent Epic #4542 (Hoteling implementation, DEC-094) |
| **Status** | shipped — read + per-client visibility toggle. The open question about also wiring `GetStudentsForTeacherHandler`/`EstablishTeacherEdgeHandler`/`SeverTeacherEdgeHandler` on this same page is resolved as **explicitly deferred** — see *Scope boundary* below |

## Purpose

The teacher-facing surface over DEC-097's **derived** teacher↔client relationship: a list of every client the teacher has taught, computed from the append-only `TeacherClientAct` chain, with a per-client control to hide a relationship from their own view (DEC-097 owner ruling Q4). Nothing here is stored relationship state — the relationship *is* the chain, and this body is a read over it plus one write: the hide preference.

Reached at `/practitioner/settings?active=clients`, a category in the Settings ring (§5a: a ring of tabs, line-rows below, no dock — each row saves itself). Two handlers existed with **no caller anywhere in `src/Web/`** before this task (`GetClientRelationshipsForTeacherHandler`, `SetTeacherClientVisibilityHandler`) — this body is the first and only caller.

## Archetype call — Settings, not Feed

Per-touch canon check (AGENTS.md, `frontend-ux` skill): FlowOS's three archetypes are Feed / Form / Settings, and a **management list is a feed cell** under the current design direction (page-canon §6, retiring `/admin/*`'s old dedicated-route exception). This surface was measured against that rule and kept as a **Settings category**, not folded into Стрічка, for reasons specific to it:

- It is not a projection of *recent* domain events into a scrolling "зараз"-focused drum — it is the **full, all-time** portable relationship ledger a teacher owns (DEC-097), closer to "who are my clients" than to "what happened lately."
- The one interactive element per row is a **boolean preference that saves itself inline** — exactly the shape §4a defines for Settings ("a ring of tabs with inline-saving line-rows... no dock, each row saves itself") and exactly what `NotificationsSettingsBody` already does for notification-channel preferences. A feed row's per-item action is normally a dock action or a detail-sheet open, neither of which fits a two-state toggle.
- The direct structural precedent already in the codebase, `TrustLedgerSettingsBody`, is the same shape: a private, self-only depth view retired from a dedicated route into a Settings category (#2323) rather than folded into the feed. This body follows that precedent instead of inventing a third pattern.

Flagged explicitly per the skill's "if a surface doesn't cleanly fit one of the three, stop and check canon" rule: this is a judgment call, recorded here rather than made silently.

## Domain grounding (do not invent entities)

- Read: `GetClientRelationshipsForTeacherHandler.HandleAsync(GetClientRelationshipsForTeacherQuery(TeacherId, IncludeHidden))` (`FlowOS.Modules.Relationships.Application.Queries`) → `IReadOnlyList<ClientRelationshipSummary>`. This body always passes `IncludeHidden: true` — a hidden relationship must still be visible **here**, with its toggle reflecting `Hidden = true`, or the teacher could never find it again to un-hide it.
- Write: `SetTeacherClientVisibilityHandler.HandleAsync(SetTeacherClientVisibilityCommand(TeacherId, ClientActorId, Hidden))`. Per-client, not a coarser toggle (DEC-097 owner ruling Q4) — there is one `FlowCheckbox` per row, never a single page-level switch. Refuses with `relationships.no_client_relationship` if the profile no longer exists; shown as an inline error message above the list (the same shape `TrustLedgerSettingsBody`'s `_message` uses), not a toast, since the row itself does not disappear on failure — the checkbox's own state is left as it was before the failed toggle.
- `ClientRelationshipSummary(ClientActorId, DisplayLabel, Hidden, RelationshipStartedAt, LastActAt, ActCount)` (`ITeacherClientRepository.cs`) — every field this body renders comes from this DTO; nothing is computed client-side beyond formatting.
- Both handlers are already registered (`RelationshipsInfrastructureExtensions.cs`); this task adds the Web-layer caller only (`IClientRelationshipsClient`, ADR-0014 scope-isolated, mirroring `TrustLedgerClient`) — no domain or application code changes.

## Row content (DoD)

Each row is an `AssistRow` with `Icon="clients"`:

- **Title** — `DisplayLabel` when the teacher has set one; otherwise the fallback **"N contacts since ⟨date⟩"** (`ClientRelationships.ContactsSinceFallback.{One,Few,Many}`, Ukrainian 3-form pluralised via `ProfileMetaFormatter.Plural`'s compound-template overload, #4577).
- **Detail** — always present regardless of whether Title is a label or the fallback: `"Since ⟨RelationshipStartedAt⟩ · last ⟨LastActAt⟩ · N acts"` (`ClientRelationships.Detail.{One,Few,Many}`), so all four DoD data points (label-or-fallback, relationship-started, last-act, act-count) are on screen even when the fallback's own date/count duplicate part of the Detail line — duplication here is cheap and keeps the Detail line's shape identical for every row, labelled or not.
- **Trailing** — a `FlowCheckbox` bound to `!Hidden` (the box reads "visible", not "hidden" — a positive-sense control per component-canon's toggle convention), disabled while its own row's toggle is in flight (a `HashSet<PlatformActorId>` of in-flight client ids, so one row's save never disables its neighbours).

## States

| State | Shown |
|---|---|
| **Loading** | `aria-busy` text line, `ClientRelationships.Loading` — a skeleton row set would be the richer treatment; a single-line loading text was kept consistent with `TrustLedgerSettingsBody`'s own `Loading` state rather than introducing a second loading idiom in the same ring for a body this simple |
| **Empty** | `ClientRelationships.EmptyTitle` + `ClientRelationships.EmptyHint` — states what creates a relationship (a class together), not "no data" |
| **Populated** | the `AssistRow` list above |
| **Toggle error** | an inline `role="alert"` message above the list, `crs-message--error`; the checkbox itself is not optimistically flipped — `_relationships` only updates after the command succeeds |

No dock, no page-level primary action (§4a) — each row's checkbox is the entire interaction surface.

## Scope boundary — the other three orphaned handlers (resolved, not open)

DEC-097 explicitly does **not** unify this studio-derived `TeacherClientAct` chain with the separate, no-studio `TeacherStudentEdge`/`ClientBase` flow (DEC-094/DEC-097 owner ruling Q5). Three handlers for that *other* flow — `GetStudentsForTeacherHandler`, `EstablishTeacherEdgeHandler`, `SeverTeacherEdgeHandler` — are also currently orphaned, tracked in `OrphanedHandlerGuardTests.KnownOrphans` under **#2559**, a pre-existing issue for "the teacher-edge surface was never built," filed before this task and independent of it.

**Decision: deferred, not built here.** Building all four together on one page would visually and conceptually merge two relationships DEC-097 deliberately keeps separate — a studio-mediated teaching history versus a directly-established platform edge with no studio in between. #2559 already exists as the tracking issue for the second surface; no new issue is filed by this task. `OrphanedHandlerGuardTests.KnownOrphans` is updated only for the two handlers this task resolves (`GetClientRelationshipsForTeacherHandler`, `SetTeacherClientVisibilityHandler`); the #2559 three remain listed.

## Not built in this task

- Sorting/filtering/search over the relationship list (no DoD requirement; the query has no paging today either — `ITeacherClientRepository.GetClientRelationshipsForTeacherAsync` returns the full set).
- Opening a relationship into a detail view (e.g. the full act history) — the summary row is the whole surface; DEC-097 records the chain, it does not require a drill-in UI for it.
- The teacher setting/editing `DisplayLabel` itself — the DoD scopes this task to the read + the visibility toggle only; the label's own write path (if any) is a separate slice.
