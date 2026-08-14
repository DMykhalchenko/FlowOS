# Practitioner profile edit (`/practitioner/profile/edit`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/profile/edit` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/EditProfilePage.razor` |
| **Layout** | `MainLayout` (explicit override, same as `/practitioner/settings`) |
| **Auth** | auth (base `[Authorize]`) — own-mode only, no `{slug}`/peer variant |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the canon **editing surface** (`SettingsShell` reused): a ring over the active category's inline body; no page-level primary action, each category saves itself. |
| **Mockup** | *(none authored — a single-category page reusing `SettingsShell`'s existing shell, not a new visual surface; per AGENTS.md "never invent a parallel mockup/artifact")* |
| **Эталон** | `docs/ui/components/Profile/spec.md` §4a, page-canon §5a |
| **Status** | live — ships **Основне** (bio #2773 + city/location **#2823**) + **Галерея** (#2324) categories |

## Purpose

`/practitioner/profile`'s own-mode **§4a edit-form drum** — the structured owner surface for editable profile fields beyond the hero's own inline quick-edits (avatar, location). Per `docs/ui/components/Profile/spec.md`, the full ratified drum is **Фото · Основне · Дисципліни · Галерея**; this page ships **Основне** (bio #2773 + city/location **#2823** — one body: a FlowTextarea for the bio and a suggestion-driven `PlaceSuggestField` for the city (**#3886** — the same Places/Photon mechanism StudioSettingsBody's address row shipped in #3519/#3529, extended to a shared component), both persisted on the dock's Save; blank bio clears it, the city is set/updated when provided) and **Галерея** (#2324). The rest are unbuilt: avatar already has its own inline hero edit, Дисципліни already lives in `/practitioner/settings`, and the name/handle slice of Основне has no editor yet — none are decided here.

## Entry point

Reached from the **single «Редагувати» button** on `/practitioner/profile` (#2823 — `Profile.razor`'s `EditHref`), replacing the old per-field edit links. `/practitioner/media-library` is also a deep-link fallback into this page (`?active=gallery`), mirroring the `#1890` settings-drum redirect pattern.

## Component inventory

`SettingsShell` (`FlowRing Variant="Settings"` + `FlowMasterDetail`, the same shared shell `/practitioner/settings`/`/me/settings`/`/admin/settings` already use — §4a is one canonical editing-surface pattern, not settings-specific despite the component's historical naming) · `ProfileBioEditBody` (`main` = «Основне», the default category — a `FlowTextarea` for bio + a `PlaceSuggestField` for the city (#3886), dock-Save persists both via `SetBioAsync` + `SetLocationAsync`, blank clears each; #2823) · `ProfileGalleryEditBody` (`gallery`).

## Behaviour

- `[SupplyParameterFromQuery(Name = "active")]` defaults to `"bio"` (the first, primary category) — the same pre-activation pattern `SettingsPage.razor` uses, so a deep link (from `Profile.razor` or the `/practitioner/media-library` redirect) can pre-select a category.
- `_categories` is a plain list (`bio`, `gallery` today) so future categories (Фото/name-handle/Дисципліни, if ever built here) extend it without reshaping the page.
- No hard gate, no `ShellGateState` interaction — unlike `/practitioner/settings`, this page has no onboarding-blocking category.

## Required states (page-canon §8)

Delegated entirely to the active category body — see `../media-library/spec.md`'s Required states section for `ProfileGalleryEditBody`'s own loading/empty/error/max-reached states. This page itself has no loading/error state of its own (no data fetch at this level).

## Discrepancies / backlog

- Фото, the name/handle slice of Основне, and Дисципліни are spec'd in `docs/ui/components/Profile/spec.md` but not built here — whether/how they should join this drum (vs. staying where they already live) is an open question for whoever picks that up next. Про себе (the bio slice) shipped in #2773.
