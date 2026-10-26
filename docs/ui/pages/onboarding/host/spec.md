# Host onboarding (`/onboarding/host`) — page spec

| field | value |
|---|---|
| **Route** | `/onboarding/host` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Onboarding/HostOnboardingPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | auth |
| **Archetype** | Public-Marketing (auth surface) — see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/FirstRun.html`, `canvas/NewSpace.html`, `canvas/DeskWizard.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-ONBOARDING-001 (page-canon §5) |
| **Status** | scaffolded — spec pending → this pass |

## With `Release.Spaces.PremisesWizard` on — the page hands over to the premises wizard (#8552 layer 3/3, owner 2026-10-26)

The five-step premises wizard «Новий простір» (`/practitioner/spaces/new`, boards `NewSpace` … `NewSpace5`, `DeskWizard`) is the same act this page performs — a tenant, the Host role, the claim — with the boards' steps, and it replaces this page behind the flag: the page answers an already-provisioned person as before (home, «Актуальне») and sends everyone else to the wizard, drawing nothing of its own meanwhile. Every door that led here (the settings card, the launcher, the sign-up intent, the unavailable-studio screen) is unchanged: they still point at `/onboarding/host`. **While the flag is off, this page is the only way in and is the wizard described below.** The flag and this page go together once the wizard is checked on staging (`docs/process/feature-flags.md`).

The wizard's entry page lives outside `Components/Pages/Practitioner/`: that folder's `_Imports.razor` puts `[Authorize(Policy = PractitionerOrHost)]` on every page in it, and the person this flow is for is neither a host nor a teacher yet — found live, where the hand-over ended in `/error/403`. **The folder's layout goes with its policy:** `_Imports.razor` also sets `@layout PractitionerGateLayout`, the gate that sends a teacher whose disciplines are not declared to `/settings?active=teach-disciplines`; the page now sits in the default layout, so that gate does not run on this route. That is intended — hosting a place is not teaching, and `/onboarding/host`, which this wizard replaces, never ran that gate either.

## Purpose

Note this page name is slightly misleading relative to page-canon §5: it is **not** the first-run hard-gate wizard (that lives on the settings surface, discipline-first). This is the multi-step flow that provisions a **new tenant** (studio/place) for a user activating the Host facet — reached from the settings ring's «Роль і студії» Studio card, and (since #6673) as the first screen of an account registered through a `?intent=host` door (see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) → *Registration intent*). The intent only brings the person here. The tenant still exists only after this wizard's final POST. It is a genuine step-wizard, distinct from the drum/category-based onboarding gate the rest of page-canon §5 describes; treat it as an intentional exception, not evidence the gate pattern was abandoned.

## The Teacher precondition is retired (#2562, owner ruling 2026-07-12)

The wizard used to demand the **Teacher** role and **silently redirect** anyone else to `/me/settings`. That produced a closed loop: settings offered the «Активувати студію» card to every non-host — deliberately, since #2377 made the Role tab unconditional *precisely so a single-facet student could reach these cards* — and the wizard behind it bounced the student straight back to the page they came from, saying nothing. From the outside it is indistinguishable from a broken wizard, which is how the owner reported it.

The precondition had no domain to stand on. It was asserted on **two doors** (this page's guard and `/account/activate-host`, the latter still redirecting to a `/settings` route that no longer exists) and on **none of the act**: `/account/complete-host-onboarding` provisions a tenant with no role check at all, so the rule guarded the approach and not the deed.

**A host is responsibility for a PLACE (RES-005, page-canon §6c B); teaching is a different responsibility.** A person who owns a space and does not teach in it is an ordinary case, not an anomaly. So the progression student → teacher → host is gone: the Host facet is activated on its own terms, and the Teacher card beside it stays what it always was — an independent facet.

## Domain grounding

- **No role precondition.** Any authenticated user without a tenant may open the wizard.
- Already-provisioned users (a `tenant_id` claim already present) are redirected home, to «Актуальне» (`/me/feed`, #6368; the workspace under #6318) — this page cannot be revisited to edit an existing tenant.
- Completion posts to `/account/complete-host-onboarding`, which is the actual tenant-provisioning boundary (server-side, out of this page's scope).

## Component inventory

Plain text inputs (`.ob-text-input`, not `FlowLineField`) and plain checkboxes (`.ob-checkbox-input`, not the canon Checkbox rule — `accent-color: --take`, native chrome) grouped in `.ob-group` blocks · **`AuthDock`** per step (Back/Use-my-name · Next/Submit, the confirm key lit).

**Dock reachability (#2683).** `.ob-shell` gets the same `flex:1` desktop rule `SignInPage.razor.css`'s `.auth-view` has, so `AuthDock`'s shared desktop `margin-top:auto` (app.css) has free space to push into and the dock sits at the bottom of the window — same as sign-in. Without it, the dock rendered inline right after the last content element; with the long discipline list (step 3) that put the Next button far below the fold, reading as a missing button. **No theme toggle** (owner ruling #2683, live on staging 2026-07-13) — this is an authenticated, focused, mid-flow wizard, not an anonymous entry point. Since **#3850** this is no longer a *suppression*: `AccountLayout` renders no toggle for anyone, the auth funnel's pages compose [`AuthLangTheme`](../../../components/AuthLangTheme/spec.md) themselves, and this page simply does not. Same result, no suppress-list to keep in sync — and none of the staleness bugs that list produced (#2674, #4042).

## Behaviour — 4-step linear wizard (client-side `_step` int, no URL/query reflection)

| Step | Content | Dock left | Dock right |
|---|---|---|---|
| 1 | Studio name (free text) | "Cancel" (`<a>`, not a button — plain link to `/settings` — the unified settings tree this wizard is reached from, #6499; it was `/me/settings` before the three rings became one, #6951) · "Use my name" (prefills from the signed-in user's email local-part) | "Next" (disabled until non-empty) |
| 2 | Street address · City (both optional) | "Back" → step 1 | "Next" (always enabled) |
| 3 | Discipline picker — **`DisciplineMultiSelect` in `Inline` mode** (component-canon §2 — Discipline multiselect; FlowOS#4104, supersedes the step-local `.ob-disc-row` markup). No trigger/collapse — the panel's row list renders directly, since it is the step's only content. Each discipline is a tonal line-row separated by hairlines (never a wrapping pill/checkbox grid — that was a §6a violation); a selected row tones in its **element colour** (§2 — colour is the signal, the element itself is never labelled) and shows a check. Ordered by taxonomy `Element` | "Back" → step 2 | "Next" |
| 4 | First space — name + capacity (**#2564**: the host names their first `Hall` here instead of discovering a hardcoded «Простір студії» afterward). Prefilled with the studio name + `StudioProvisioning.DefaultSpaceCapacity` (20), both editable; capacity keeps the existing `> 0` domain invariant | "Back" → step 3 | "Open my studio" — submits the real form (`POST /account/complete-host-onboarding`) carrying all four steps' values as hidden fields |

No client-side validation on step 3 requiring at least one discipline — an empty selection can be submitted (server-side enforcement, if any, is out of this page's scope). Step 4's space name reuses the same non-empty rule as step 1's studio name (Next/submit disabled until non-empty); capacity falls back server-side to the default if left blank or invalid, exactly as `CreateHallCommand`'s existing capacity invariant already requires (`schedule.hall_capacity_invalid`).

**Why here, not a separate first-space wizard.** #2603 made studio provisioning always create exactly one `Hall` — previously with a hardcoded name/capacity nobody chose. #2564 (space authoring belongs to the wizard and settings, not the calendar) turns that silent default into the one question this wizard was always going to need to ask anyway: this is the host's first space, described once, at the moment the studio itself is described. It is not a second, independent space-creation flow — see [`../../practitioner/venues/spec.md`](../../practitioner/venues/spec.md) for adding/editing spaces afterward, now reached from Settings (page-canon §5a) rather than the calendar.

### Copy is resource-backed, all four steps (#4732)

Every string on this page was **hardcoded English** — the four headlines, their subtexts, the field
labels and placeholders, the dock keys and their `aria-label`. A Ukrainian host therefore walked a
wizard whose on-screen keyboard and discipline names («Хатха», «Пілатес») were Ukrainian and whose own
copy was not, and reported it three times from staging before it was filed.

The step table above quotes the English copy because that is what the design says; the strings
themselves are unchanged. What changed is where they come from: `PublicResource` under the
`HostOnboarding.*` prefix (`Onboarding.*` is taken — it is the *student* disciplines gate, a different
page), with `Common.Back`/`Common.Next` reused from `SharedResource` rather than duplicated.

Two placeholders are **localized, not translated**: the address examples are «вул. Тестова, 1» and
«Київ» in Ukrainian, not a rendering of "12 Oak Lane" and "Portland". A placeholder's job is to show the
shape of a plausible answer, and a Portland street does not do that for the audience this product has.

**Step 4's confirm key is «Відкрити», not «Відкрити студію»** (owner call, 2026-08-31). Measured live
at 390px: the `AuthDock` key's label slot renders 72px wide, and «Відкрити студію» needs 106px — it
showed as «Відкрити …». The ceiling was not this page's: the ENGLISH «Open my studio» needed 86px in the
same slot and had truncated since before this work, and `AuthDock` is shared across the whole auth
funnel, so raising it was a sweep of its own — **#4815, shipped**: the key now grows sideways to fit its
label instead of ellipsising it (matching FlowDock's own #3332 fix), so the slot is no longer a fixed
72px ceiling. The shortened «Відкрити» here predates that fix and is left as-is — a translation choice,
not a workaround forced by the ceiling anymore; reverting it to the fuller «Відкрити студію» is a
separate, optional call for whoever owns that copy.

The report named steps 1 and 3; a peer's comment added step 2; reading the page found step 4 and the
dock in the same state. **Fixing the two steps that were reported would have left three-quarters of the
defect in place**, which is why `EveryStep_RendersItsCopyInTheResolvedCulture` walks the whole wizard in
both cultures, and a second guard reads the committed markup for any hardcoded copy that comes back —
element text **and** the four attributes that carry copy (`placeholder`, `title`, `alt`, `Label`/
`AriaLabel`), with no minimum length, because the dock's `aria-label` and a four-letter key like "Next"
are exactly the shapes an earlier draft of that guard was blind to. It carries a control per shape.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | The one remaining guard (already-provisioned → `/me/feed`, #6368) runs in `OnInitializedAsync` before any step renders, so a host with a studio never sees the wizard flash. It is a redirect to somewhere the user *wants* to be, which is why it may stay silent — unlike the retired role guard, which returned the user to the page they had just left with no explanation. **A refusal must say why; only a fulfilment may be quiet.** |
| validation failure | Step 1 has a client-side non-empty gate on Next (disabled button, no message); steps 2–3 have none. |
| mutation pending | Not implemented — the final "Open my studio" submit has no disabled/loading state during the POST. |

Other rows (empty data, partial failure, forbidden, tenant missing, background refresh) don't apply — this is a linear client-held form, not a data surface.

## Discrepancies / backlog

- **Resolved (#6499):** step 1 had no way out of the wizard short of the browser/OS back gesture — no
  cancel/close affordance, and the wizard's own `_step` int carries no URL/query reflection, so what
  native back actually did here was unverified. Steps 2–4 already had a way back (to the previous
  step, not out of the wizard); only step 1 had none at all. Fixed with a plain `Cancel` link
  (`Common.Cancel`, matching `SignOutPage`'s own cancel key — a link, not a submit, so leaving the
  wizard costs nothing server-side) to `/settings` (was `/me/settings`, #6951), leftmost in the step-1 dock, same left-for-away
  / right-for-confirm convention steps 2–4 already use for Back/Next.
- **Resolved (#2815):** step 3 rendered a **flat feed line-row list** (`.ob-disc-row`, component-canon §6a — "lists … pickers … are the flat line-row form of the same law … if you reach for a box, stop"), replacing the old wrapping pill/checkbox grid (`.ob-option`/`.ob-checkbox-input`), which was a §6a box-not-line violation. That aligned onboarding with the canon list law but left it a **distinct code path** from the settings-surface `DisciplineChips` (a chip cloud) — deferred **path-B** unification (owner: onboarding-only first, 2026-07-16).
- **path-B CLOSED (FlowOS#4104, owner ruling 2026-08-14):** step 3 now renders `DisciplineMultiSelect` in `Inline` mode — the same component the settings/gate surfaces use in `Dropdown` mode. The `.ob-disc-row` markup and its per-page CSS are retired; the visual law (tonal element-toned row + check glyph, no checkbox chrome) is unchanged, only the code path is shared. See [`../../../components/DisciplineMultiSelect/spec.md`](../../../components/DisciplineMultiSelect/spec.md).
- Step 1's "studio name" free-text and steps 2's address fields use plain `.ob-text-input`, not `FlowLineField` — same drift as most of the rest of this facet.
- No progress indicator across the 3 steps (no "1 of 3", no drum/dots) — a user has no sense of how much is left, which the editing-surface canon (component-canon §4a) addresses via the drum-of-blocks pattern with a ✓ per filled block; this page instead hides step count entirely.
