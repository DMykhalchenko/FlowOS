# Practitioner profile (`/practitioner/profile`) — page spec

> **Retired by D52-P10 (owner 2026-11-09, #9865).** The page no longer exists: `/practitioner/profile` only redirects — to the owner's public page `/p/{slug}` (with the note and «Опублікувати» for a draft or a suspended profile, boards `PublicProfileOwnDraft` / `PublicProfileOwnSuspended` and the Desk pair; see `pages/p/[slug]/spec.md`), to the page of the space for a host with no practitioner profile, to «Налаштування · Профіль і вхід» for a person with neither. The pieces of the old page live elsewhere: «Редагувати» in «Налаштування · Профіль і вхід» and «Викладання · Напрями»; «Редагувати галерею» in the «Галерея» row (D52-P9) or the owner's tap on their hero, and the sheet closes back to where it was opened (`from=settings|public`); «Де викладає» on the public page. The text below describes the page as it was and is kept for the record.

| field | value |
|---|---|
| **Route** | `/practitioner/profile` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Profile/PractitionerProfilePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Board** | `canvas/TeachDisc.html`, `canvas/TeachDiscDetail.html`, `canvas/TeachDiscPublic.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001, page-canon §5a |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **Профіль** dock destination for a practitioner (Teacher or Host facet) — own-mode edit surface (page-canon §5a). Shares the `<Profile>` projection component with the anonymous public page and the student variant, gated here to `OwnEditable="true"`. Lets the actor set an avatar inline; the city shows **read-only** and a **single «Редагувати» button** (#2823) opens the §4a drum (`/practitioner/profile/edit`) for bio and gallery — the scattered per-field inline editors («+ Add city», «Edit gallery») were retired by #2823 (one Edit entry, not many), and city itself left the drum by #5602 to edit exclusively in settings' «Особисті дані», for every role. See `./edit/spec.md` and `docs/ui/components/Profile/spec.md`'s §4a section.

**The avatar here is the PERSON's — there is only one face (#2681, owner ruling 2026-07-14: «залишаємо одне обличчя»).** This page's upload used to write `PractitionerProfile.Avatar` while `/me/profile` wrote `FlowOSUser.AvatarRef`, so a practitioner had **two faces on two screens**, each screen internally consistent and neither aware of the other: change your photo here, and the one on `/me/profile` still looked back at you — and vice versa. The image was never role-scoped (both uploads wrote it under `MediaScope.ForPlatform(actorId)`, keyed to the human); only the pointer was. Both screens now read and write the same person pointer via `IPersonAvatarClient`, and `PractitionerProfile.Avatar` is gone from the domain. A role is a **facet** of a human (ADR-0016, #2583) — a facet has no face of its own.

**Ratified design (smith, 2026-07-07, #2131) — supersedes the role-scoped quick-actions direction it replaced. SHIPPED (#2150).** No button row: below the hero, Teacher gets «про себе» → gallery → «Де викладає» (events taught, **studio-focus** — studio-icon avatar, `discipline · city` eyebrow); Host gets about → halls (chips: name · capacity) → gallery → «Заняття в студії» (**teacher-focus** — colored teacher avatars, `зал · discipline` eyebrow). Event rows reuse the feed row law (component-canon §6) with the focus shifted per role.

## Component inventory

Shared `Profile` component (hero: avatar + role label + disciplines + location + meta) with:

- **`AboutContent`** — for a Host, the halls block (`pf-hall-chip`, name · capacity) from `_hero.Halls` (`PractitionerProfilePage.razor:66-73`, wired via `GetPractitionerHeroAsync`, #2150). The «про себе» bio text itself is still absent (see Discrepancies) — the read-model has no bio field.
- **`ListContent`** — the «Де викладає» / «Заняття в студії» list of `ProfileEventRow`s over `_hero.TaughtEvents` (`:76-99`), `Focus` resolved per role (`ProfileEventFocus.Studio` for a teacher, `.Teacher` for a host).
- **The taught list is a calendar, and each row opens its class (#6364).**
  - **Order.** Newest class first, by **when the class happened**: `ActOccurrence.ExpectedEndAt`, not `SealedAt`. The list used to follow seal order, and a seal lands whenever the sweep, the host or the timeout gets to it. So a late-sealed class jumped ahead of every class held after it, and two classes sealed in the same instant came back in arbitrary order (measured on the dev DB). The owner read that as "a list with no order", and that was correct.
  - **Month groups.** Rows sit under a month eyebrow («Вересень 2026»), in the `pf-list-eb` style the list heading already uses, so a teacher can find a class by when it was. Only months with a class get an eyebrow; there are no empty months.
  - **Row content.** The detail line is `d MMM · HH:mm · N/M присутні`: date, time, and present/capacity. The word is there because a bare fraction is ambiguous. N counts Present Student parts; `M` is dropped when the slot has no capacity.
  - **Row target.** Every row is a link to `/me/event/{SlotId}`. That page's past state shows the attendee count, and **to the person who taught the class it also shows the names** («Присутні»; `components/EventDetail/spec.md` → *A class that has happened*). The owner chose (2026-09-26) the existing event page over an inline expansion or a separate journal page: there is one event surface, not two.
- The existing gallery (`ShowGallery`/`GalleryRefs`), which **opens centred on the practitioner's first photo** (`FocusGalleryRef`; D52-P7, DEC-177 — the order of the gallery is the cover, there is no separate «default» photo any more; the data migration `DropPractitionerDefaultGalleryRef` moved every designated photo to position 0). Reordering in the gallery editor is how the cover is chosen.

- **«Переглянути публічно» (#6696)** — a second own-mode link beside «Редагувати», to `/p/{slug}`: the page
  a visitor from Instagram or search sees. It is drawn only when the profile is **public** — a
  `PractitionerProfile` exists AND is `Active` (`ProfileHeroDto.IsPublic`): a slug alone is not enough,
  because `/p/{slug}` does not resolve for a profile whose Намір has not been declared (`p/[slug]/spec.md`),
  and a link to a not-found page is worse than none. Same tab. A Host with no practitioner profile has no
  public page and so no link (the same posture as withholding «Редагувати», #4735). Canon:
  `page-canon.md` → *App ↔ public edges (#6696)*; the component parameter is documented in
  `components/Profile/spec.md`.

The retired role-scoped `Actions` anchor row (`.pf-ak`) is gone from the live page — `pf-ak` has no occurrence anywhere under `src/`.

## Notice for a profile that is not Active (#9518)

Above the hero, only for the owner of a `PractitionerProfile` whose status is not Active (`ProfileHeroDto.ProfileStatus`): a dashed note saying the profile is not published, studios do not find it in search and there is no public page. **Draft** carries the key «Опублікувати» — a tinted pill inside the note, right-aligned under its text (owner 04.11: one row, one pill; not full width and not centred) — which runs `ActivatePractitionerProfile` and reloads the hero in place, so the notice goes without a page reload and «Переглянути публічно» appears. **Suspended** has its own text and no key: it is not the owner's to lift. Active, and a person with no profile, see nothing. Boards: `PublicProfileOwnDraft`, `PublicProfileOwnSuspended` (390), `DeskPublicOwnDraft`, `DeskPublicOwnSuspended` (1440).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text `@Localizer["ProfileSocial.Loading"]`, `aria-busy="true"` — no skeleton. |
| empty (no profile yet) | **Teacher facet only.** Message + a plain text link (`.flow-btn-link`) to `/practitioner/settings/disciplines` to create one — not a canon lit-key CTA. A **non-Teacher never reaches this state**: their hero builds without a `PractitionerProfile` (see Behaviour), because the link this state offers is Teacher-policy'd and a host following it lands on `/error/403` (#4735). The link is additionally guarded on the Teacher role at the point it is rendered, so a future caller that reaches this branch anyway cannot re-create the defect. |
| forbidden (403) | Not handled by this page — but the page is **not** Teacher-only: it is deliberately `PractitionerOrHost`, since `FacetRoutes.Profile` maps both facets here (page-canon §5a). Nothing on it may link to a Teacher-policy'd route without branching on the facet first. |
| mutation pending (avatar upload) | `AvatarBusy` flag passed to `Profile`; no equivalent busy flag for the location save. |
| mutation failure (avatar) | **Silently swallowed** — `InvalidOperationException` from a rejected avatar (bad type/size) is caught and dropped; the user sees no feedback that the upload failed. |
| mutation success | Both avatar and location saves call `ReloadHeroAsync()` to refresh the hero in place — no toast/confirmation, the updated hero is the only signal. |

## Behaviour

- Resolves the actor's `PlatformActorId` from the cascading auth state; if unresolved, `_loading` is cleared and the page renders nothing useful (falls through with `_hero is null`, showing the empty state) — no distinct "auth resolution failed" message.
- **A Host's hero does not require a `PractitionerProfile`, and must never be made to (owner ruling, 2026-08-30: "хост не обязан быть преподавателем, как и наоборот").** `ProfileHeroClient.GetPractitionerHeroAsync` returned `null` the moment there was no practitioner profile, for every facet alike — and in the product only Teacher activation ever creates one (`AccountEndpoints.HandleActivateTeacher`). So a real host's own «Профіль» dock destination rendered the empty state above and offered them a 403 (#4735). The demo seed hid this for a year by creating a practitioner profile for its hosts (`DemoHostActivationScenario`, `DemoStudiosWithScheduleScenario`), so every screenshot sweep photographed a host who had one.

  **The decision keys on ROLE MEMBERSHIP, not on the facet** — deliberately, and the first fix for this got it wrong. "Which hat is on" is a facet question (#2057); "what can this account own" is not, and the facet cannot answer it: `ActiveFacetState.Active` is still null while a page's own `OnInitializedAsync` runs (#2583), and `MainLayout` falls back to `held[0]` (Student) for an account with no stored preference — so a facet-keyed fix put the 403 back on every fresh circuit, and permanently for a host who had never chosen a facet. It looked fixed only because the account it was verified on happened to have `ActiveFacetRole='Host'` stored. For the same reason this page treats a **non-Teacher as a host regardless of facet**: its policy admits only Teacher or Host, so someone here without the Teacher role can only be here as one, and labelling them «Викладач» while the facet settles is simply false. A Teacher-and-Host still follows the active facet exactly as #2057 requires.

  For a non-Teacher the hero is assembled from the **person** and the **tenant**, which is #2681's rule ("the face comes from the PERSON, not the role") applied to the rest of the hero rather than to the avatar alone: display name from the account's `StudentProfile` (the one place an account's real name lives — #4375), avatar from `IPersonAvatarClient`, conducted-class count and «Заняття в студії» from `TrustSubjectRef.From(actorId)`, halls from the host's tenant. The practitioner-only fields — disciplines and the aura they weight, bio, location, declared practice years, gallery, public slug — are simply **absent**, not faked: a host who has not also activated Teacher has no practice to describe. `ShowGallery` is off and the «Редагувати» affordance is withheld in that state, because `/practitioner/profile/edit` edits a practitioner profile that does not exist and is itself Teacher-policy'd.

  A **Teacher** with no practitioner profile still yields `null` and still sees the empty state — that is the surface where creating one is the right next step, and the route it offers is one their role can open.

  One consequence, recorded rather than fixed here: whether a host has a way to set a city depends on
  which other facet(s) they hold. City editing left this page's own surface entirely by #5602 — it now
  lives on settings' «Особисті дані» (`PersonalInfoSettingsBody`), which writes to whichever of
  `PractitionerClient`/`StudentClient` the actor's profile fetch found. A host with neither a
  practitioner nor a student profile still has no store to write a city into; a host who also holds
  either facet reaches the settings row like anyone else. Not this page's own gap any more, and not
  fully closed either — recorded here because this page is where the question was first noticed.
- `_isHost` (true only for an account that does not hold Teacher — the route is the PERSON's page, D52-N1 / DEC-395 item 7; the facet no longer decides) branches the **content below the hero**, not an action row: Host → the halls chips in `AboutContent` + a teacher-focus «Заняття в студії» list; Teacher → no halls + a studio-focus «Де викладає» list. It also drives the role label, the list heading, and the list's empty copy.
- Avatar select → `SetAvatarAsync` (max 5MB, validated client-side by size only) → reload.
- **Довіра is never surfaced** on this page (matches page-canon §5a: "Довіра never shown").

## Discrepancies / backlog

- ~~**Actions render as plain `<a class="pf-ak">` anchors** — live removal tracked as a follow-up.~~ **RESOLVED (canon-rot sweep #2449)** — the action row is gone (`pf-ak` has zero occurrences under `src/`); `PractitionerProfilePage.razor:76-99` renders the `ProfileEventRow` lists the ratified design (#2131) called for.
- ~~**Failed avatar upload has no user-visible feedback** — the domain rejection (wrong type/oversized) is caught and silently discarded, leaving the user unsure whether anything happened.~~ **RESOLVED (#2492).** Every rejection path now shows a message: an oversized file (`PractitionerProfilePage.razor:213`, verified: 2026-07-12) and a domain-rejected type/size both render `flow-inline-message-warning` (client's own file, actionable); a genuinely unexpected exception — previously **uncaught entirely**, since there was no generic `catch` at all — now renders `flow-inline-message-error` instead of risking a full circuit crash (the #2453 defect class). Same client-rejection/server-failure convention #2487 established for the Gallery upload.
- **No explicit forbidden/403 panel** on the page itself — correctness depends entirely on the layout-level gate; if that gate is ever bypassed, this page has no fallback.
- **Empty-state CTA is a text link**, not the canon lit primary key (component-canon §3).
- ~~**Halls data doesn't exist yet on the host hero DTO.**~~ **RESOLVED (#2150)** — the hero carries `Halls` and the block is live: `PractitionerProfilePage.razor:66-73` renders each as a `pf-hall-chip` (name · capacity), fed by `GetPractitionerHeroAsync` (canon-rot sweep #2449).
- **«Про себе» bio text is still missing** — the ratified design puts an about block above the halls/gallery, but the profile read-model has no bio field, so `AboutContent` today carries only the host halls.
