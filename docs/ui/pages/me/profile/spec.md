# My profile (`/me/profile`) — page spec

| field | value |
|---|---|
| **Route** | `/me/profile` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/StudentProfilePage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the **Профіль** dock destination (page-canon §5a), own-mode/editable variant. |
| **Mockup** | `./mockup.html` |
| **Эталон** | page-canon §5a "Role profile hero" (`profile.html`) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The Student's own-mode Профіль dock destination — thin route wrapper around the **shared** `Profile` component (`src/Web/FlowOS.Web/Components/Shared/Profile.razor`), the same presentational surface the Practitioner/Host variants use, in "student mode": practice-time is absent, a "classes attended" count sits on the meta line, and `ShowGallery="false"` (page-canon §5a: "a student consumes events and carries no gallery").

## Component inventory

`Profile` (shared component — frosted-avatar hero with discipline-colour nebula aura, `FlowPlate`-hosted actions, own-mode inline-editable avatar + location) · a `pf-plate-wrap`/`FlowPlate` action group with three role actions (Заняття → `/me/bookings`, Викладачі → `/discover`, Поділитись → `/`) — matches page-canon §5a's documented Student action set exactly.

## Behaviour

- Resolves the caller's `PlatformActorId`, then fetches `IProfileHeroClient.GetStudentHeroAsync`.
- No hero (`_hero is null`) shows a "no profile yet" message with a link to `/me/settings/disciplines` — **a route that does not exist**, see Discrepancies.
- Meta lines are built by `ProfileMetaFormatter.Build(hero, ProfileRole.Student, Localizer)` — the student-specific formatting (attended-classes count instead of practice-time + classes-conducted) lives entirely in that formatter, not in this page.
- Own-mode inline editing is enabled only for **location** (`OnLocationSaved` wired to `StudentClient.SetLocationAsync`) — avatar upload is not wired here (`OnAvatarSelected` has no handler, so `Profile`'s upload affordance doesn't render for a student, per its own `HasDelegate` guard).
- Action links are plain `<a>` FlowPlate children, not buttons — real anchors, so they work without JS/interactivity.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Single plain "Loading…" text (`sp-state`, `aria-busy`) — no skeleton hero, unlike `../event/[SlotId]/` and `../reflection/[OccurrenceId]/` which both use skeleton blocks for their hero. |
| empty (no profile) | Plain message + a link — but the link target doesn't exist (see Discrepancies), so this is effectively a dead-end empty state today. |
| mutation pending (location save) | `_locationBusy` (inside the shared `Profile` component) disables the save button during the call — not visible in this page's own code, delegated entirely to `Profile`. |

## Discrepancies / backlog

- **Dead link in the empty state**: `ProfileSocial.CreateLink` points to `/me/settings/disciplines`, but no such route exists in this codebase — the actual disciplines category lives *inside* `/me/settings` (a `SettingsCategoryDrum` cell, not its own route; see `../settings/spec.md`). A student who somehow reaches this empty state (no hero yet) and clicks the link gets a 404.
- **Avatar editing is silently absent** rather than explicitly disabled — a student viewing their own profile sees no visual indication that avatar upload isn't available here (vs. Practitioner/Host, where presumably `OnAvatarSelected` is wired — not verified in this pass, out of the Member facet's scope).
- **No skeleton on the loading state**, unlike its sibling pages in this facet (`../event/[SlotId]/`, `../reflection/[OccurrenceId]/`) which both use a skeleton hero — a minor visual inconsistency within the same facet.
