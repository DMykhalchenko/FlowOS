# Practitioner profile (`/practitioner/profile`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/profile` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/PractitionerProfilePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001, page-canon §5a |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **Профіль** dock destination for a practitioner (Teacher or Host facet) — own-mode edit surface (page-canon §5a). Shares the `<Profile>` projection component with the anonymous public page and the student variant, gated here to `OwnEditable="true"`. Lets the actor set an avatar and a location inline on the hero, and (#2324) reach the gallery via an edit-entry link into `/practitioner/profile/edit` — see `./edit/spec.md` and `docs/ui/components/Profile/spec.md`'s §4a section.

**Ratified design (smith, 2026-07-07, #2131) — supersedes the role-scoped quick-actions direction below.** No button row: below the hero, Teacher gets «про себе» → gallery → «Де викладала» (events taught, **studio-focus** — studio-icon avatar, `discipline · city` eyebrow); Host gets about → halls (chips: name · capacity) → gallery → «Заняття у студії» (**teacher-focus** — colored teacher avatars, `зал · discipline` eyebrow). Event rows reuse the feed row law (component-canon §6) with the focus shifted per role. **Implementation-pending**: `PractitionerProfilePage.razor` still renders the old role-scoped `Actions` slot documented below — the event lists depend on the shared feed-row component landing from #2130's implementation (#2137) first, so this pass updates canon (mockup + spec + page-canon §5a) without touching the live page yet.

## Component inventory (current — pending #2137)

Shared `Profile` component (hero: avatar + role label + disciplines + location + meta) · `FlowIcon` (action icons: calendar, room, teacher-profile, schedule, studio-collaboration, share). No `FlowPlate`/dock wrapper — actions render as a bare `<Actions>` slot of anchor tags (`.pf-ak` class), not composed onto a canon plate. This action row is **retired** per the ratified design above; not yet removed from the live page. Also missing from the live page today: the about block, gallery-adjacent "Де викладала"/"Заняття у студії" event lists, and (host) the halls block — all target #2137's shared components.

**Target inventory:** `Profile` hero (unchanged) + about text + existing gallery (`ShowGallery`/`GalleryRefs`, already wired) + a halls block (host only, new data) + the event list built from the same feed-row component #2130 introduces, with `Focus="Studio"` (teacher) or `Focus="Teacher"` (host).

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
- `_isHost` (from the `Host` role claim) branches the **Actions** slot: Host → Events (`/admin/schedule`) · Місце (`/admin/settings/studio`) · Викладачі (`/admin/practitioners`) · Share; Teacher → Заняття (`/practitioner/schedule`) · Студії (`/practitioner/spaces`) · Share. Matches page-canon §5a's Practitioner/Host action grouping intent, but rendered as bare links, not a `FlowPlate → menu`.
- Share action links to the anonymous public page `/p/{slug}` (falls back to `/practitioner/profile` if no slug yet).
- Avatar select → `SetAvatarAsync` (max 5MB, validated client-side by size only) → reload. Location save → `SetLocationAsync` → reload.
- **Довіра is never surfaced** on this page (matches page-canon §5a: "Довіра never shown").

## Discrepancies / backlog

- **Actions render as plain `<a class="pf-ak">` anchors** — retired per the ratified no-button-row design (#2131); removing them (rather than converting to a `FlowPlate → menu` as page-canon §5a previously called for) is now the target state. Live removal tracked as a follow-up once the shared feed-row component (#2137) exists to replace them with the event lists.
- **Failed avatar upload has no user-visible feedback** — the domain rejection (wrong type/oversized) is caught and silently discarded, leaving the user unsure whether anything happened.
- **No explicit forbidden/403 panel** on the page itself — correctness depends entirely on the layout-level gate; if that gate is ever bypassed, this page has no fallback.
- **Empty-state CTA is a text link**, not the canon lit primary key (component-canon §3).
- **Halls data doesn't exist yet on the host hero DTO** — `ProfileHeroDto` has no hall/venue collection; the halls block in the ratified design needs a read-model addition before it can be wired live (out of this pass's docs-only scope).
