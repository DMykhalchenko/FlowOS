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

**Ratified design (smith, 2026-07-07 #2131 → slimmed 2026-07-16 #2905).** No button row: the student own-mode profile is a **pure identity hero**, not an action surface and not a feed. #2131 hung «Останні заняття» (last completed events as `ProfileEventRow`s) below the hero — but that list is **the same data as «Актуальне»'s scroll-back** (past attended classes, teacher-focus), in a *separate* row vocabulary (`ProfileEventRow` — the 5th row style), so two surfaces answered «where are my classes». #2905 removes it: the attended stream lives in «Актуальне» (where #2903 routes History), and the profile keeps only **identity** — a count is identity, a list is a feed. In its place, a single «Всі заняття →» `AssistRow` link-row into `/me/feed`. **Student own-mode ONLY** — teacher/host profiles are PUBLIC showcases where a work list is legitimate and `ProfileEventRow` stays for them.

## Component inventory

`Profile` (shared component — frosted-avatar hero with discipline-colour nebula aura, own-mode inline-editable location; the "classes attended" **count** on the meta line is retained — identity, not a list). Below the hero, in `ListContent`: the membership fact-row (below) + a single navigable «Всі заняття →» `AssistRow` (Href `/me/feed`) that replaces the retired «Останні заняття» `ProfileEventRow` list (#2905). The three-action `Actions` row (Заняття / Викладачі / Поділитись, retired #2131) and the event list (retired #2905) are both gone from the student page; `ProfileEventRow` itself remains for the practitioner/host public profiles.

**Membership fact-row (#2903).** The `ListContent` also carries the student's active membership(s),
moved here when `/me/membership` folded (that page is now a redirect). Rendered as an `AssistRow`
under a «Абонемент» eyebrow, in the shared feed row-law (component-canon §6a), NOT the retired
`.me-card--membership` box:

- **`до D MMM` is a DATE, rendered as stored (#3066).** It is never passed through a timezone the way a
  class time is (#3058): a membership boundary is a calendar day, not a moment, so converting it can only
  move it — and `ToLocalTime()` did exactly that, harmlessly on the UTC server and one day EARLIER
  anywhere west of it. The membership is valid through the whole of that day.
- **Populated:** one `Static` `AssistRow` per active studio membership (a student holds at most one
  per studio, cross-tenant) — title `Абонемент · N візитів · до D MMM`, studio name as the context
  eyebrow. `Static` because a membership is a fact the student cannot change from this row.
- **Empty:** one navigable `AssistRow` → `/discover` («Абонемента ще немає · Знайти студію») — a row
  with a real destination, never a hint stranded under the hero.

The membership fact-row (added #2903) survives the #2905 slimming as a hero-adjacent fact.

## Behaviour

- Resolves the caller's `PlatformActorId`, then fetches `IProfileHeroClient.GetStudentHeroAsync`.
- No hero (`_hero is null`) shows a "no profile yet" message with a link to `/me/settings/disciplines` — a real route (`Student/DisciplinesSettingsPage.razor`, canon at `../settings/disciplines/spec.md`).
- Meta lines are built by `ProfileMetaFormatter.Build(hero, ProfileRole.Student, Localizer)` — the student-specific formatting (attended-classes count instead of practice-time + classes-conducted) lives entirely in that formatter, not in this page.
- Own-mode inline editing is enabled only for **location** (`OnLocationSaved` wired to `StudentClient.SetLocationAsync`). Since **#4081** that editor is a `PlaceSuggestField` (locality-only Places/Photon suggestions, the same entry the studio city row and `/practitioner/profile/edit` → Основне offer) with an explicit Save key, not the raw boxed `<input>` it shipped as. Suggestions stay an **accelerator, never a gate** — a city typed straight through and saved without ever opening the menu is a first-class path, and a dead provider costs the menu, not the field.
  - **Why this page still edits in place at all**, when #2823 folded per-field editors into the §4a drum everywhere else: a student has exactly one editable field here and no drum route exists. #4081 ruled a `/me/profile/edit` route + shell + page canon disproportionate for one field, and recorded the trigger for revisiting it in `../../../components/Profile/spec.md` → *Discrepancies* — the moment this page gains a second editable field.
  - The claim that "avatar upload is not wired here" is **stale**: `StudentProfilePage` wires `OnAvatarCropped` / `OnAvatarTooLarge` / `OnAvatarUnsupported` (#2666/#2933), so the hero's upload affordance does render for a student.
- «Останні заняття» renders `_hero.AttendedEvents`; an empty collection shows a quiet in-list `ProfileSocial.RecentClassesEmpty` line, not a boxed empty panel.
- **Membership fact-row (#2903):** fetches `IStudentMembershipClient.GetActiveMembershipsAsync` (cross-tenant) and renders one `Static` `AssistRow` per active membership, or a single navigable `→ /discover` row when there are none. Guarded so a membership-query failure degrades to no fact-row rather than blanking the profile. The page passes its **`PlatformActorId`**, and the client resolves that actor to the person's CRM client row in each studio — a membership is stored under a **CRM `ClientId`**, which is minted per studio and is not the Identity user id (#3961: the page passed the user id, so the «none» row showed for every student who held one; the empty state and the broken state looked identical).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Skeleton hero (#2905) — a centred avatar circle + name/meta bars (`sp-skel*`, `aria-busy`, pulse honouring `prefers-reduced-motion`), matching the skeleton pattern of `../event/[SlotId]/` and `../reflection/[OccurrenceId]/`. Replaces the former plain "Loading…" text. |
| empty (no profile) | Plain message + a link to `/me/settings/disciplines` (a real route — see `../settings/disciplines/spec.md`). |
| mutation pending (location save) | `_locationBusy` (inside the shared `Profile` component) disables the save button during the call — not visible in this page's own code, delegated entirely to `Profile`. |

## Discrepancies / backlog

- ~~**Dead link in the empty state**: `ProfileSocial.CreateLink` points to `/me/settings/disciplines`, but no such route exists.~~ **STALE (canon-rot sweep #2449)** — the route exists and always resolves: `Components/Pages/Student/DisciplinesSettingsPage.razor:1` declares `@page "/me/settings/disciplines"`, and it carries its own canon at `../settings/disciplines/spec.md`. No 404.
- ~~**Avatar editing is silently absent** rather than explicitly disabled — a student viewing their own profile sees no visual indication that avatar upload isn't available here.~~ **STALE (#4081)** — avatar upload is wired (`OnAvatarCropped`/`OnAvatarTooLarge`/`OnAvatarUnsupported`, #2666/#2933); there is nothing absent to signal.
- ~~**No skeleton on the loading state**, unlike its sibling pages.~~ **RESOLVED (#2905)** — the loading state now renders a skeleton hero (`sp-skel*`), matching `../event/[SlotId]/` and `../reflection/[OccurrenceId]/`.
- ~~**Live page not yet migrated to the ratified no-button-row design** (#2131).~~ **RESOLVED** — the migration landed: `StudentProfilePage.razor:35-78` passes no `Actions` slot and renders the «Останні заняття» `ProfileEventRow` list instead (canon-rot sweep #2449).
