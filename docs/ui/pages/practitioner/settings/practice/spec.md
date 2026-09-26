# Practice qualities (`/practitioner/settings/practice`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/settings/practice` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/PracticeSettingsPage.razor` |
| **Layout** | `MainLayout` — explicit override of the folder's `PractitionerGateLayout` (`Practitioner/_Imports.razor`): a read-only depth view, not gate-relevant, so it opts out of the hard-gate check rather than risk being blocked by it. |
| **Auth** | auth (page's own `[Authorize]` + `AuthorizationPolicies.Practitioner` inherited from `Pages/Practitioner/_Imports.razor` — both apply) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing) |
| **Mockup** | *(none — pure redirect, nothing to mock; `mockup.html` in this folder documents the pre-#1890 full-render surface and is historical only)* |
| **Эталон** | page-canon §5a ("Довіра never shown publicly or numerically") — historical context for the retired inline view, not applicable to this redirect |
| **Status** | deep-link fallback (#1890) |

## Purpose

Not a content-rendering page. `/practitioner/settings/practice` is a **deep-link fallback**: the read-only per-discipline "practice quality" depth view (`PracticeSettingsBody` — two derived meters, Saturation and Glow) now lives only inside `/practitioner/settings` (the ring/`SettingsShell` surface, `practice` category), reached from the ring's own `practice` tab. This route exists so external/legacy links keep resolving; on load it immediately client-side-navigates to `/practitioner/settings?active=practice`.

## Component inventory

None — the page renders nothing, it only redirects.

## Behaviour

`OnInitialized` unconditionally calls `Nav.NavigateTo("/practitioner/settings?active=practice")`. No query-string forwarding — there is no inbound param this route needs to carry through.

## Required states (page-canon §8)

N/A — the route never renders; there is nothing to have a loading/empty/error state.

## Discrepancies / backlog

- Uses `NavigateTo` without `replace: true` — the fallback route lingers in browser history, so back-navigation from `/practitioner/settings?active=practice` returns here and bounces forward again instead of leaving the deep-link hop out of the history stack. Minor UX nit, not a correctness bug.
- `mockup.html` in this folder still shows the pre-#1890 hand-rolled meter-row surface — kept for historical reference, not a current design target. The meters (`pq-step`/`pq-dot`) still aren't a canon component in the live `practice` ring category either, per `PracticeSettingsBody`'s own behaviour — worth flagging to a future component-track pass, not this route-level spec. Since #6289 the two meters are named by a visible legend above the list («Глибина» · «Практика») and each carries an accessible name («Глибина: 3 з 5»); their names used to live only in a `title=`, invisible on touch and to a screen reader.
- **"No profile resolved" and "zero disciplines" still collapse into the same empty-state copy — still true live, tracked at the component level only.** `PracticeSettingsBody` falls through to the identical `Profile.PracticeQualitiesNone` branch whether `_qualities` is null because profile/auth-state resolution failed, or because the profile genuinely has zero disciplines recorded — a practitioner who hits a transient resolution failure sees the same "no practice qualities yet" message as one who legitimately has none, with no way to distinguish the two. This was flagged in the pre-#1890 page spec; it hasn't been fixed, it has simply moved with the component into `/practitioner/settings`'s `practice` category. No component-level spec for `PracticeSettingsBody` exists yet to carry this forward — flagging it here so it isn't silently lost from canon.
