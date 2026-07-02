# Practitioner profile (`/practitioner/profile`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/profile` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/PractitionerProfilePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001, page-canon §5a, `brand-assets/pages/profile.html` |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **Профіль** dock destination for a practitioner (Teacher or Host facet) — own-mode edit surface (page-canon §5a). Shares the `<Profile>` projection component with the anonymous public page and the student variant, gated here to `OwnEditable="true"`. Lets the actor set an avatar and a location, and surfaces role-scoped quick actions.

## Component inventory

Shared `Profile` component (hero: avatar + role label + disciplines + location + meta) · `FlowIcon` (action icons: calendar, room, teacher-profile, schedule, studio-collaboration, share). No `FlowPlate`/dock wrapper — actions render as a bare `<Actions>` slot of anchor tags (`.pf-ak` class), not composed onto a canon plate — see Discrepancies.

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

- **Actions render as plain `<a class="pf-ak">` anchors**, not a `FlowPlate → menu` — page-canon §5a explicitly calls for "grouped actions (FlowPlate → menu)" on this exact surface. Component-canon §4 also forbids a stack of full-width/ungrouped action buttons as a pattern; this page's flat action row is the gap.
- **Failed avatar upload has no user-visible feedback** — the domain rejection (wrong type/oversized) is caught and silently discarded, leaving the user unsure whether anything happened.
- **No explicit forbidden/403 panel** on the page itself — correctness depends entirely on the layout-level gate; if that gate is ever bypassed, this page has no fallback.
- **Empty-state CTA is a text link**, not the canon lit primary key (component-canon §3).
