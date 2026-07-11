# My profile (`/me/profile`) — page spec

| field | value |
|---|---|
| **Route** | `/me/profile` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/StudentProfilePage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the **Профіль** dock destination (page-canon §5a), own-mode/editable variant. |
| **Mockup** | `./mockup.html` |
| **Эталон** | page-canon §5a "Role profile hero" |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The Student's own-mode Профіль dock destination — thin route wrapper around the **shared** `Profile` component (`src/Web/FlowOS.Web/Components/Shared/Profile.razor`), the same presentational surface the Practitioner/Host variants use, in "student mode": practice-time is absent, a "classes attended" count sits on the meta line, and `ShowGallery="false"` (page-canon §5a: "a student consumes events and carries no gallery").

**Ratified design (smith, 2026-07-07, #2131) — supersedes the FlowPlate action-row direction it replaced. SHIPPED.** No button row: the profile is identity + a role-scoped event list, not an action surface. Below the hero, «Останні заняття» — the student's last completed events as feed rows (component-canon §6) with **teacher-focus** (the person who taught it is the row's name/avatar), element-tinted avatar, `✓ відвідано` + date. This is live: `StudentProfilePage.razor:35-78` passes no `Actions` slot and renders the `ListContent` «Останні заняття» list of `ProfileEventRow`s from `_hero.AttendedEvents`.

## Component inventory

`Profile` (shared component — frosted-avatar hero with discipline-colour nebula aura, own-mode inline-editable location) + the «Останні заняття» `ListContent` list of `ProfileEventRow`s with `Focus="ProfileEventFocus.Teacher"`, `Completed="true"` (`✓ відвідано`) and the date as the row detail. The retired three-action `Actions` row (Заняття / Викладачі / Поділитись) is gone from the live page.

## Behaviour

- Resolves the caller's `PlatformActorId`, then fetches `IProfileHeroClient.GetStudentHeroAsync`.
- No hero (`_hero is null`) shows a "no profile yet" message with a link to `/me/settings/disciplines` — a real route (`Student/DisciplinesSettingsPage.razor`, canon at `../settings/disciplines/spec.md`).
- Meta lines are built by `ProfileMetaFormatter.Build(hero, ProfileRole.Student, Localizer)` — the student-specific formatting (attended-classes count instead of practice-time + classes-conducted) lives entirely in that formatter, not in this page.
- Own-mode inline editing is enabled only for **location** (`OnLocationSaved` wired to `StudentClient.SetLocationAsync`) — avatar upload is not wired here (`OnAvatarSelected` has no handler, so `Profile`'s upload affordance doesn't render for a student, per its own `HasDelegate` guard).
- «Останні заняття» renders `_hero.AttendedEvents`; an empty collection shows a quiet in-list `ProfileSocial.RecentClassesEmpty` line, not a boxed empty panel.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Single plain "Loading…" text (`sp-state`, `aria-busy`) — no skeleton hero, unlike `../event/[SlotId]/` and `../reflection/[OccurrenceId]/` which both use skeleton blocks for their hero. |
| empty (no profile) | Plain message + a link to `/me/settings/disciplines` (a real route — see `../settings/disciplines/spec.md`). |
| mutation pending (location save) | `_locationBusy` (inside the shared `Profile` component) disables the save button during the call — not visible in this page's own code, delegated entirely to `Profile`. |

## Discrepancies / backlog

- ~~**Dead link in the empty state**: `ProfileSocial.CreateLink` points to `/me/settings/disciplines`, but no such route exists.~~ **STALE (canon-rot sweep #2449)** — the route exists and always resolves: `Components/Pages/Student/DisciplinesSettingsPage.razor:1` declares `@page "/me/settings/disciplines"`, and it carries its own canon at `../settings/disciplines/spec.md`. No 404.
- **Avatar editing is silently absent** rather than explicitly disabled — a student viewing their own profile sees no visual indication that avatar upload isn't available here (vs. Practitioner/Host, where presumably `OnAvatarSelected` is wired — not verified in this pass, out of the Member facet's scope).
- **No skeleton on the loading state**, unlike its sibling pages in this facet (`../event/[SlotId]/`, `../reflection/[OccurrenceId]/`) which both use a skeleton hero — a minor visual inconsistency within the same facet.
- ~~**Live page not yet migrated to the ratified no-button-row design** (#2131).~~ **RESOLVED** — the migration landed: `StudentProfilePage.razor:35-78` passes no `Actions` slot and renders the «Останні заняття» `ProfileEventRow` list instead (canon-rot sweep #2449).
