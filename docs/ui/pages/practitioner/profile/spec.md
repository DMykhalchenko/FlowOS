# Practitioner profile (`/practitioner/profile`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/profile` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Profile/PractitionerProfilePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001, page-canon §5a |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **Профіль** dock destination for a practitioner (Teacher or Host facet) — own-mode edit surface (page-canon §5a). Shares the `<Profile>` projection component with the anonymous public page and the student variant, gated here to `OwnEditable="true"`. Lets the actor set an avatar inline; the city shows **read-only** and a **single «Редагувати» button** (#2823) opens the §4a drum (`/practitioner/profile/edit`) for bio, location, and gallery — the scattered per-field inline editors («+ Add city», «Edit gallery») were retired by #2823 (one Edit entry, not many). See `./edit/spec.md` and `docs/ui/components/Profile/spec.md`'s §4a section.

**The avatar here is the PERSON's — there is only one face (#2681, owner ruling 2026-07-14: «залишаємо одне обличчя»).** This page's upload used to write `PractitionerProfile.Avatar` while `/me/profile` wrote `FlowOSUser.AvatarRef`, so a practitioner had **two faces on two screens**, each screen internally consistent and neither aware of the other: change your photo here, and the one on `/me/profile` still looked back at you — and vice versa. The image was never role-scoped (both uploads wrote it under `MediaScope.ForPlatform(actorId)`, keyed to the human); only the pointer was. Both screens now read and write the same person pointer via `IPersonAvatarClient`, and `PractitionerProfile.Avatar` is gone from the domain. A role is a **facet** of a human (ADR-0016, #2583) — a facet has no face of its own.

**Ratified design (smith, 2026-07-07, #2131) — supersedes the role-scoped quick-actions direction it replaced. SHIPPED (#2150).** No button row: below the hero, Teacher gets «про себе» → gallery → «Де викладала» (events taught, **studio-focus** — studio-icon avatar, `discipline · city` eyebrow); Host gets about → halls (chips: name · capacity) → gallery → «Заняття у студії» (**teacher-focus** — colored teacher avatars, `зал · discipline` eyebrow). Event rows reuse the feed row law (component-canon §6) with the focus shifted per role.

## Component inventory

Shared `Profile` component (hero: avatar + role label + disciplines + location + meta) with:

- **`AboutContent`** — for a Host, the halls block (`pf-hall-chip`, name · capacity) from `_hero.Halls` (`PractitionerProfilePage.razor:66-73`, wired via `GetPractitionerHeroAsync`, #2150). The «про себе» bio text itself is still absent (see Discrepancies) — the read-model has no bio field.
- **`ListContent`** — the «Де викладала» / «Заняття у студії» list of `ProfileEventRow`s over `_hero.TaughtEvents` (`:76-99`), `Focus` resolved per role (`ProfileEventFocus.Studio` for a teacher, `.Teacher` for a host).
- The existing gallery (`ShowGallery`/`GalleryRefs`), which **opens centred on the practitioner's designated default photo** (`DefaultGalleryRef`, #3310) — the middle tile when none is designated. The designation itself is made in the §4a drum's Галерея category (`./edit/spec.md`), not here.

The retired role-scoped `Actions` anchor row (`.pf-ak`) is gone from the live page — `pf-ak` has no occurrence anywhere under `src/`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text `@Localizer["ProfileSocial.Loading"]`, `aria-busy="true"` — no skeleton. |
| empty (no profile yet) | Message + a plain text link (`.flow-btn-link`) to `/practitioner/settings/disciplines` to create one — not a canon lit-key CTA. |
| forbidden (403) | Not handled by this page — relies entirely on `PractitionerGateLayout` + the `Practitioner` policy redirecting non-Teachers before render. |
| mutation pending (avatar upload) | `AvatarBusy` flag passed to `Profile`; no equivalent busy flag for the location save. |
| mutation failure (avatar) | **Silently swallowed** — `InvalidOperationException` from a rejected avatar (bad type/size) is caught and dropped; the user sees no feedback that the upload failed. |
| mutation success | Both avatar and location saves call `ReloadHeroAsync()` to refresh the hero in place — no toast/confirmation, the updated hero is the only signal. |

## Behaviour

- Resolves the actor's `PlatformActorId` from the cascading auth state; if unresolved, `_loading` is cleared and the page renders nothing useful (falls through with `_hero is null`, showing the empty state) — no distinct "auth resolution failed" message.
- `_isHost` (from the `Host` role claim / active facet) branches the **content below the hero**, not an action row: Host → the halls chips in `AboutContent` + a teacher-focus «Заняття у студії» list; Teacher → no halls + a studio-focus «Де викладала» list. It also drives the role label, the list heading, and the list's empty copy.
- Avatar select → `SetAvatarAsync` (max 5MB, validated client-side by size only) → reload. Location save → `SetLocationAsync` → reload.
- **Довіра is never surfaced** on this page (matches page-canon §5a: "Довіра never shown").

## Discrepancies / backlog

- ~~**Actions render as plain `<a class="pf-ak">` anchors** — live removal tracked as a follow-up.~~ **RESOLVED (canon-rot sweep #2449)** — the action row is gone (`pf-ak` has zero occurrences under `src/`); `PractitionerProfilePage.razor:76-99` renders the `ProfileEventRow` lists the ratified design (#2131) called for.
- ~~**Failed avatar upload has no user-visible feedback** — the domain rejection (wrong type/oversized) is caught and silently discarded, leaving the user unsure whether anything happened.~~ **RESOLVED (#2492).** Every rejection path now shows a message: an oversized file (`PractitionerProfilePage.razor:213`, verified: 2026-07-12) and a domain-rejected type/size both render `flow-inline-message-warning` (client's own file, actionable); a genuinely unexpected exception — previously **uncaught entirely**, since there was no generic `catch` at all — now renders `flow-inline-message-error` instead of risking a full circuit crash (the #2453 defect class). Same client-rejection/server-failure convention #2487 established for the Gallery upload.
- **No explicit forbidden/403 panel** on the page itself — correctness depends entirely on the layout-level gate; if that gate is ever bypassed, this page has no fallback.
- **Empty-state CTA is a text link**, not the canon lit primary key (component-canon §3).
- ~~**Halls data doesn't exist yet on the host hero DTO.**~~ **RESOLVED (#2150)** — the hero carries `Halls` and the block is live: `PractitionerProfilePage.razor:66-73` renders each as a `pf-hall-chip` (name · capacity), fed by `GetPractitionerHeroAsync` (canon-rot sweep #2449).
- **«Про себе» bio text is still missing** — the ratified design puts an about block above the halls/gallery, but the profile read-model has no bio field, so `AboutContent` today carries only the host halls.
