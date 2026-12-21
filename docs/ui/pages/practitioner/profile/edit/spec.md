# Practitioner profile edit (`/practitioner/profile/edit`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/profile/edit` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/EditProfilePage.razor` |
| **Layout** | `MainLayout` (explicit override, same as `/practitioner/settings`) |
| **Auth** | auth (base `[Authorize]`) — own-mode only, no `{slug}`/peer variant |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the canon **editing surface** (`SettingsShell` reused): a ring over the active category's inline body; no page-level primary action, each category saves itself. |
| **Mockup** | *(none authored — a single-category page reusing `SettingsShell`'s existing shell, not a new visual surface; per AGENTS.md "never invent a parallel mockup/artifact")* |
| **Эталон** | `docs/ui/components/Profile/spec.md` §4a, page-canon §5a |
| **Status** | live — **gallery-only** since **#6958**. «Основне» (handle/slug #5129 + «про себе» #2773 + practice-since #2818) and «Соцмережі» (#5514) moved to settings' «Профіль» ([`PersonalInfoSettingsBody`](../../../../components/PersonalInfoSettingsBody/spec.md)); this page now hosts **Галерея** (#2324) only, and every other `?active=` redirects to `/settings?active=profile`. (city/location #2823 had already moved out by #5602.) |

## Purpose

`/practitioner/profile`'s own-mode **§4a gallery editor** — the one profile-scoped editable surface that
stays off the settings tree. Per `docs/ui/components/Profile/spec.md`, the full ratified drum was **Фото ·
Основне · Дисципліни · Галерея**; **#6958** retired this page's **Основне** and **Соцмережі** categories
to settings' «Профіль» ([`PersonalInfoSettingsBody`](../../../../components/PersonalInfoSettingsBody/spec.md),
the «було→стало» E1/E2 of [`../../settings/spec.md`](../../settings/spec.md)), so a person edits their
handle, «про себе», practice-since and соцмережі in the same place as their name and city. What **stays
here** is **Галерея** (#2324) — the own-mode photo gallery with «зробити головним» (E3: gallery is a
Profile-page concern, not a settings one); the avatar keeps its own inline hero quick-edit on
`/practitioner/profile`. Фото/Дисципліни remain unbuilt (avatar is the hero's inline edit, Дисципліни
lives in settings' `teach-disciplines`).

## Entry point

Reached from the **gallery-edit affordance** on `/practitioner/profile` (`Profile.razor`'s
`GalleryEditHref` → `?active=gallery`, #2324). `/practitioner/media-library` is also a deep-link fallback
into it (`?active=gallery`), mirroring the `#1890` settings-drum redirect pattern. The hero's single
**«Редагувати»** button (`EditHref`) no longer points here — since #6958 it opens
`/settings?active=profile`, where «Основне»/«Соцмережі» now live.

## Component inventory

`SettingsShell` (`FlowRing Variant="Settings"` + `FlowMasterDetail`, the shared §4a editing-surface shell)
· `ProfileGalleryEditBody` (`gallery` — `<Gallery Editable>` up to 12 photos, 10 MB cap, inline-save per
upload/remove/set-default; the dock's «Готово» just closes back to `/practitioner/profile`).
`ProfileBioEditBody` and `ProfileSocialLinksEditBody` are **deleted** (#6958) — their fields are now
instant-apply rows in `PersonalInfoSettingsBody`.

## Behaviour

- `[SupplyParameterFromQuery(Name = "active")]`: **`gallery` is the only category that renders here.** Any
  other value — the retired `main`/`bio`/`social` ids, or a bare `/practitioner/profile/edit` with no
  `?active=` (the old default was `main`) — **redirects to `/settings?active=profile`** in
  `OnInitialized`, so every old deep-link, bookmark and the former `EditHref` keep working and nothing
  404s or renders an empty drum. The redirect is the page's own (`OnInitialized`), not a `SettingsDeepLinks` route-map entry — that map covers the three legacy `/settings` routes, not this one; `EditProfilePageTests` covers the redirect (the gallery render is verified live via CDP + `ProfileGalleryEditBodyTests`).
- `_categories` is a one-item list (`gallery`) so a future profile-scoped category can extend it without reshaping the page.
- No hard gate, no `ShellGateState` interaction — this page has no onboarding-blocking category.

## Handle, «про себе», practice-since, Соцмережі — moved to settings (#6958)

These fields left this page for settings' «Профіль» category — their full behaviour (handle
availability states + the changed-handle warning, now written **on commit** rather than on a batch Save
since §5a has no dock; practice-since; «про себе»; the seven per-network social rows and per-row refusal)
is specified in [`../../../../components/PersonalInfoSettingsBody/spec.md`](../../../../components/PersonalInfoSettingsBody/spec.md)
→ *The practitioner profile block (#6958)*, and the public region the handle/socials feed is unchanged
([`../../../p/[slug]/spec.md`](../../../p/%5Bslug%5D/spec.md)). The domain write paths (`SetSlugAsync`,
`SetBioAsync`, `SetPracticeSinceAsync`, `SetSocialLinksAsync`, `IsSlugAvailableAsync`) are the same; only
their host component changed.

## Required states (page-canon §8)

Delegated entirely to the active category body — see `../media-library/spec.md`'s Required states section for `ProfileGalleryEditBody`'s own loading/empty/error/max-reached states. This page itself has no loading/error state of its own (no data fetch at this level); its only own behaviour is the `OnInitialized` redirect of every non-`gallery` `?active=` to `/settings?active=profile`.

## Discrepancies / backlog

- Фото and Дисципліни are spec'd in `docs/ui/components/Profile/spec.md` but not built as drum categories — avatar is the hero's own inline edit, Дисципліни lives in settings' `teach-disciplines`. Since #6958 left this page gallery-only, whether anything else ever joins the drum is moot unless a new profile-scoped (non-settings) editable surface appears.
- **A changed handle still leaves the old URL dead** — no redirect from the previous slug, no `PractitionerSlugChanged` event (#5129's deliberate non-fix, unchanged by the move to settings). The changed-handle warning remains the whole mitigation; the day a redirect is wanted it needs the event, a history of prior slugs, and a reservation rule. Tracked where the field now lives.
