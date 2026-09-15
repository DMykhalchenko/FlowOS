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
| **Status** | live — ships **Основне** (handle/slug **#5129** + bio #2773; city/location **#2823** shipped here too, moved out by **#5602**) + **Соцмережі** (**#5514**) + **Галерея** (#2324) categories |

## Purpose

`/practitioner/profile`'s own-mode **§4a edit-form drum** — the structured owner surface for editable profile fields beyond the hero's own inline quick-edit (avatar). Per `docs/ui/components/Profile/spec.md`, the full ratified drum is **Фото · Основне · Дисципліни · Галерея**; this page ships **Основне** (handle/slug **#5129** + bio #2773 — one body: a `FlowLineField` for the public handle and a FlowTextarea for the bio, both persisted on the dock's Save; blank bio clears it, the handle is written only when it actually changed) and **Галерея** (#2324). City/location shipped in «Основне» too under #2823, via a suggestion-driven `PlaceSuggestField` (#3886); **#5602 moved it out** to settings' «Особисті дані», for every role — a person's city edits in exactly one place, never on a profile-scoped drum. The rest are unbuilt: avatar already has its own inline hero edit, Дисципліни already lives in `/practitioner/settings`, and the **name** half of Основне's name/handle slice still has no editor here (the display name edits in `/practitioner/settings` identity row, #3887) — none are decided here.

## Entry point

Reached from the **single «Редагувати» button** on `/practitioner/profile` (#2823 — `Profile.razor`'s `EditHref`), replacing the old per-field edit links. `/practitioner/media-library` is also a deep-link fallback into this page (`?active=gallery`), mirroring the `#1890` settings-drum redirect pattern.

## Component inventory

`SettingsShell` (`FlowRing Variant="Settings"` + `FlowMasterDetail`, the same shared shell `/practitioner/settings`/`/me/settings`/`/admin/settings` already use — §4a is one canonical editing-surface pattern, not settings-specific despite the component's historical naming) · `ProfileBioEditBody` (`main` = «Основне», the default category — a `FlowLineField` for the **public handle** (#5129) + a `FlowTextarea` for bio, dock-Save persists them via `SetSlugAsync` + `SetBioAsync`, blank clears bio; #2823 — the city field this body also carried is gone, moved to settings by #5602) · `ProfileSocialLinksEditBody` (`social` = «Соцмережі», **#5514** — one `FlowLineField` per network in the
canon order Instagram · Telegram · Facebook · TikTok · YouTube · Viber · Сайт, all batched into the same
dock Save via `SetSocialLinksAsync`; an emptied field clears that network, an unparsable one is refused on
its own row and the Save is refused as a whole) · `ProfileGalleryEditBody` (`gallery`).

## Behaviour

- `[SupplyParameterFromQuery(Name = "active")]` defaults to `"bio"` (the first, primary category) — the same pre-activation pattern `SettingsPage.razor` uses, so a deep link (from `Profile.razor` or the `/practitioner/media-library` redirect) can pre-select a category.
- `_categories` is a plain list (`bio`, `social`, `gallery` today) so future categories (Фото/name-handle/Дисципліни, if ever built here) extend it without reshaping the page.
- No hard gate, no `ShellGateState` interaction — unlike `/practitioner/settings`, this page has no onboarding-blocking category.

## Handle (public URL) — «Основне», #5129

The practitioner's public profile is routed by slug (`../../p/[slug]/spec.md`), and until #5129 that
slug was derived once from the display name at `PractitionerProfile.Create` with no owner-facing way
to change it. It is now the **first field of «Основне»**, above practice-since / bio (city, the
field it used to sit above too, moved to settings by #5602):
the handle is the profile's *address*, and the fields under it are what the address points at —
hierarchy, not habit.

- **Shape.** A `FlowLineField` (component-canon §2 line-field law — no boxed input), label
  «Посилання на профіль», value = the bare slug. The full URL is not an editable string: the
  read-only prefix (`<host>/p/`) renders as the field's own **hint line** carrying the resulting
  address, so the practitioner sees what they are building without being able to break the route
  around it.
- **Feedback fires on COMMIT (blur / Enter), not per keystroke.** `FlowLineField` binds on `change`
  deliberately — per-keystroke round-trips on Blazor Server reset the box to the lagging parent
  value mid-typing and drop characters (the component's own class comment). So availability is
  checked when the field commits, and the issue's «live uniqueness feedback while typing» is
  answered as *live on commit*: a per-keystroke check here would have to bypass the canon binding
  rule to exist at all. Four states, `aria-live="polite"`: **checking**, **free**, **taken**, and
  **invalid** — a shape the value object refuses (too short, a space, an edge hyphen) or a field the
  practitioner emptied. Invalid is deliberately NOT folded into «taken»: the handle is not someone
  else's, it is not a handle, and the two ask for different corrections.
- **Changing it breaks every existing link — stated, not implied.** Whenever the committed value
  differs from the one the page loaded, a warning line appears naming the **old** URL and saying it
  will stop working: bookmarks, QR codes, and anything already shared point at the old slug and
  there is **no redirect** from it. The warning is a state of the field, not a modal — the §4a
  editing surface has one confirm affordance (the dock's Save) and does not stack a dialog on it.
- **Validation is the domain's, surfaced in place.** `practitioner.slug_required`,
  `slug_length_invalid`, `slug_format_invalid` (3–60 chars, `a–z 0–9 -`, not edge-hyphenated) and
  `slug_already_taken` all reach the user as localized text through `DomainErrorLocalizer`, in the
  body's existing inline message line — the same path bio and practice-since errors already take.
- **Unchanged handle writes nothing.** Save calls `SetSlugAsync` only when the value actually moved,
  so re-saving «Основне» for a bio edit cannot fail on a uniqueness race against the profile's own
  slug. An **emptied** handle is a change, not a no-op, and is refused before any write at all.
- **The handle is written LAST of the three fields, on purpose.** Bio and practice-since are
  benign and idempotent; this one has a consequence *outside* the app — every existing link to the
  old `/p/{slug}` dies the moment it lands. So it happens only after everything that could still
  fail has succeeded. Written first (the shape this shipped as until review), a later bio rejection
  left the practitioner reading an error banner while their public address had already changed and
  the warning had vanished with it — an error message that is true about the save and false about
  what the save did.


## Соцмережі — handle or URL, and why refusal is per-row (#5514)

The public region this feeds, the fixed network list, and why rows render a label rather than a brand
mark are all decided in [`../../../p/[slug]/spec.md`](../../../p/%5Bslug%5D/spec.md) → *Соцмережі*. Why
this category exists at all rather than seven more fields in «Основне» is in
[`../../../../components/Profile/spec.md`](../../../../components/Profile/spec.md) → *«Соцмережі» is a
FIFTH category*. What is specified here is the editor's behaviour:

- **One `FlowLineField` per network, always all seven, in canon order.** Present-but-empty rather than
  add-a-row: the set is fixed and small, so a blank field already says «you can put Instagram here» —
  which an «+ додати мережу» key would have to say in a second step, and would introduce a
  dynamic-list pattern §4a does not have.
- **Both input forms are accepted** — the handle (`@maria`, or bare `maria`) and any URL on that
  network's own host. Viber and Сайт take an absolute URL only. The value is **normalized to the absolute
  URL at the write**, so what is stored is always linkable and the public page parses nothing.
- **Refusal is per-row and the Save is refused as a whole.** An unparsable value shows
  `.flow-inline-message-error` under its own field (which network is wrong is the one thing the
  practitioner needs to know) and no field is written — a partial Save of a batch form would leave the
  body showing values that are not what is stored. Same posture as «Основне»'s slug guard: the domain is
  the authority, the field-level message is how it is said.
- **Blank clears.** Emptying a row removes that network on Save, and clearing every row leaves the public
  region absent entirely. There is no confirm step: the value is self-declared, unverified, and
  re-typeable in seconds.
- **States**: loading (the profile fetch, one `aria-busy` line), a group-level inline message for the
  write outcome, and per-field error lines as above. No availability check exists or could — nothing
  about an off-platform handle is knowable from here, and a tick that implied otherwise would be the
  verification claim the public spec forbids.

## Required states (page-canon §8)

Delegated entirely to the active category body — see `../media-library/spec.md`'s Required states section for `ProfileGalleryEditBody`'s own loading/empty/error/max-reached states. This page itself has no loading/error state of its own (no data fetch at this level).

`ProfileSocialLinksEditBody`'s own states are listed in its section above. `ProfileBioEditBody`'s own states: **loading** (the profile fetch, one `aria-busy` line), **error /
success** (one inline message line, `role="alert"` / `role="status"`), and — added by #5129 — the
handle's four availability states above (**checking · free · taken · invalid**, `aria-live="polite"`)
plus the **changed-handle warning**. The availability states are advisory: the authority is the domain
guard the Save path runs, so a slug taken between the check and the Save still fails loudly rather than
silently overwriting.

Both the pre-flight and the write **parse the shape before touching the repository**, because
`FindBySlugAsync`'s EF implementation calls `PractitionerSlug.From` *inside its query predicate* — a
lookup-first handler surfaces EF's own "exception while evaluating a LINQ query parameter" message,
which the caller then localizes into `Error: <EF internal string>` rather than into the
`slug_format_invalid` sentence this page exists to show.

## Discrepancies / backlog

- Фото, the **name** half of Основне's name/handle slice (the handle half shipped in #5129), and Дисципліни are spec'd in `docs/ui/components/Profile/spec.md` but not built here — whether/how they should join this drum (vs. staying where they already live) is an open question for whoever picks that up next. Про себе (the bio slice) shipped in #2773.

- **A changed handle leaves the old URL dead, and #5129 deliberately did not fix that.** No redirect
  from the previous slug, and no `PractitionerSlugChanged` domain event — the issue records both as
  open design questions rather than prerequisites. The warning line is the whole mitigation today;
  the day a redirect is wanted, it needs the event, a history of prior slugs, and a rule for how long
  an abandoned handle stays reserved against re-registration by someone else (which is a trust
  question, not a routing one).
