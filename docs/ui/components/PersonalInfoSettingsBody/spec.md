# PersonalInfoSettingsBody — spec

| field | value |
|---|---|
| **Type** | `PersonalInfoSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/PersonalInfoSettingsBody.razor` |
| **Canon** | page-canon §5a (settings row-law) |
| **Category** | id `personalInfo`, label `Settings.Section.PersonalInfo` («Особисті дані» / "Personal info" — the same value `SecuritySettingsBody`'s own section header used to render, reused under a new key) |
| **Status** | live — split out of `SecuritySettingsBody` (#5323); extended with the **practitioner profile block** (handle · practice-since · «про себе» · соцмережі), absorbed from `/practitioner/profile/edit` «Основне»+«Соцмережі» (#6958); **avatar row + full public URL with copy** (#7059) |

Instant-apply line-rows, same law as `StudioSettingsBody`/`SecuritySettingsBody`'s Personal info section
before it — no dock, no Save button, each row commits on the change that leaves it.

## What moved here, and why (#5323)

Owner's own diagnosis (screenshot of `/me/settings → Безпека`): «скопилось неприлично много контролов»
— the category had grown by **proximity**, not by **meaning**. Display name and the student-only social
media link only ever sat in Безпека because they render next to the phone row; neither is an
authenticator. The split line is the owner's own: **authenticators, password, sessions** stay in
Безпека; identity metadata moves here.

- **Display name** — `<FlowLineField Name="DisplayName">`, unchanged write path: commits via
  `AccountEndpoints.RenameFacetsAsync` through `PractitionerClient.SetDisplayNameAsync`/
  `StudentClient.SetDisplayNameAsync`, `MaxLength="@ProfileDisplayName.MaxLength"` (#5217), inline
  `.flow-inline-message-error` on rejection through `DomainAction.TryAsync`. `DisplayName` is **not** a
  person-level field: it lives separately on `PractitionerProfile.DisplayName`/`StudentProfile.DisplayName`
  (set once at Create/Provision, pre-#3887). The write updates **whichever of the two profiles the actor
  actually has**, best-effort; neither existing shows `SecuritySettings.Status.NoProfile` inline rather
  than a write failure. Does **not** touch `PractitionerProfile.Slug` — slug stays the deliberate,
  separate `SetSlug` path, so a rename never breaks an existing `/p/{slug}` link.
- **Social media link** — `<FlowLineField Name="SocialMediaLink" Type="url" Required="false">`, rendered
  only when `ShowSocialMediaLink="true"` (today: only `Student/SettingsPage.razor` — client/student-only,
  owner ruling #4789; Practitioner and Admin settings render this component without the parameter, so the
  row is absent there, unchanged behaviour). Carries a `Hint` (#4844's mechanism, #5601, extended #5827)
  stating the field accepts **any** well-formed link — `SocialMediaLink.TryCreate` has no network
  restriction, so the fix for the label not naming a network is to say it accepts any, not to narrow it
  to one — and, since #5827, naming what a bare `@handle` (no domain) still needs, because
  `SocialMediaLink.TryCreate` has no network to resolve a handle against the way the practitioner-facing
  `SocialLink` editor does. Commits via `UserManager.UpdateAsync` after
  `user.SetSocialMediaLink(...)`/`ClearSocialMediaLink()` — a person-level field on `FlowOSUser`, following
  `SocialMediaLink.TryCreate` (well-formed absolute http/https URL, or — since #5827 — a scheme-less
  domain link like `instagram.com/username`, normalized to `https://` on accept). **Additive-only**: a blank submit
  *clears* the field rather than being rejected as required — this field has no presence requirement
  anywhere, and never gates booking/enrollment.
- Both fields are pre-filled with the current value (`Value="@_displayName"`/`Value="@_socialMediaLink"`)
  read in `OnInitializedAsync`. Save feedback is a single group-level inline message (`_message`/
  `_isError`), the same `flow-inline-message` convention `StudioSettingsBody`/`SecuritySettingsBody` use.
- **Does not carry a header repeating its own name** — the category tab already says «Особисті дані»; the
  field-name label on each row is sufficient (matches `AppearanceSettingsBody`/`PrivacySettingsBody`,
  neither of which re-prints its own category name as an internal section header).
- **Row order is deliberate hierarchy, not append-at-the-end.** Name (primary identity) first, then the
  student-only social link (#4789, already sat here before city arrived), then city last — the field
  the owner's #5602 report was actually about, and the most recently added, closes the row.
- **City (#5602)** — a [`PlaceSuggestField`](../PlaceSuggestField/spec.md) (locality-only Places/Photon
  suggestion entry, #3886's shared mechanism), same instant-apply row law as every other row here:
  `ValueChanged` fires on commit or a suggestion pick and writes immediately, no dock. Moved here from
  the two places it used to edit — the student profile hero's inline editor (`/me/profile`) and the
  practitioner's «Основне» drum category (`/practitioner/profile/edit`) — per the owner's rule: a
  person's city edits in exactly **one** place, for every role, and the profile itself only ever shows
  it (`Profile`'s `pf-meta` line reads it, read-only, unchanged). Pre-filled from whichever facet(s) the
  actor holds (`practitionerProfile?.Location ?? studentProfile?.Location`, same precedence as
  `_displayName` above) and written to **every** facet the actor holds — unlike the display-name row,
  which goes through `AccountEndpoints.RenameFacetsAsync`'s exception-based "facet absent" degrade, this
  row already knows which facet(s) exist from the same `OnInitializedAsync` fetch, so it calls each
  client directly rather than guessing and catching. A blank commit is a no-op (no clear affordance —
  neither of the two editors this replaces offered one either); neither facet existing shows
  `SecuritySettings.Status.LocationNoProfile` rather than a silent no-op, mirroring `NoProfile` above.
  **Divergent-city edge case:** the pre-fill takes the practitioner value when both facets exist (same
  precedence as `_displayName`), and a commit writes that one value to every facet — so a dual-facet
  actor whose practitioner and student cities already differ loses the student one on first save here.
  Correct per the owner's one-place rule above (there is no longer a UI surface where the two could
  independently diverge again going forward), just worth stating rather than leaving as a silent side
  effect of the write-to-every-facet behaviour.
## The practitioner profile block (#6958)

Epic #6941's principle is one `/settings` tree: `/practitioner/profile/edit`'s **«Основне»** (handle +
practice-since + «про себе») and **«Соцмережі»** categories move here (the «було→стало» rows E1/E2 in
[`../../pages/settings/spec.md`](../../pages/settings/spec.md)), so the person's profile fields edit in
the same place as name and city rather than on a separate drum. **Gallery stays a Profile-page concern**
(E3, #2324) — it is not here; the **avatar** is (see *Avatar and the full public URL*, #7059). The block renders **only when the actor has a practitioner
profile** (`_hasPractitionerProfile`, already known from `OnInitializedAsync`'s own fetch — facet-
independent, like the display-name/city rows above it, because the profile is the human's regardless of
which facet is active). A pure student never sees it.

Same §5a instant-apply row-law as every other row here — each saves itself, no dock. This is the one
behavioural change from the batch-dock drum the fields came from, and it matters most for the handle:

- **Handle (public URL, #5129)** — a `FlowLineField` «Посилання на профіль», value = the bare slug, the
  read-only `<host>/p/` prefix in its hint. On commit (blur/Enter — never per keystroke, the canon
  line-field binding) the shape is validated and, if it changed, availability is checked
  (`IsSlugAvailableAsync`, advisory) — four `aria-live` states **checking · free · taken · invalid**,
  taken and invalid kept distinct (they ask for different corrections). **Because §5a has no batch Save
  to precede, a valid changed handle is written on the same commit** (`SetSlugAsync`, keyed by
  `PractitionerProfileId`), and the **change-warning naming the now-dead old `/p/{slug}`** renders as the
  commit's result rather than as a pre-Save field state — the external consequence is still *stated, not
  implied* (there is no redirect from the old slug), just stated at the moment it takes effect. An
  emptied handle is a change the domain refuses (`slug_required`), surfaced in place; the write is the
  domain's authority, the field states are advisory, so a handle taken between check and write still
  fails loudly. *(Open question flagged in the PR: whether a destructive-on-commit handle wants an
  explicit confirm affordance §5a does not currently have — the batch drum's Save used to be that
  confirm. Left as instant-apply to stay within the row-law; a confirm is a follow-up if the owner wants
  one.)*
- **Practice-since (#2818)** — `FlowLineField Type="number"`; commit writes `SetPracticeSinceAsync`
  (blank clears). Range guards are the domain's, surfaced inline.
- **«Про себе» (#2773)** — a `FlowTextarea`; commit writes `SetBioAsync` (blank clears). `MaxLength` from
  `PractitionerBio.MaxLength`.
- **Соцмережі (#5514)** — one `FlowLineField` per `SocialNetwork` in the enum's canon order; each commits
  on its own, sending the full merged set through `SetSocialLinksAsync` with that one row changed (the
  command clears a network absent-or-blank). An unparsable value shows a per-row `psl-row-error` and is
  not written; a blank clears that network. This is the person-level student `SocialMediaLink` row's
  richer sibling — the two are different storage (a practitioner's seven networks on the profile vs the
  student's single person-level link, #4789) and both may render for a dual-facet actor.

Row order is deliberate hierarchy: the always-fields (name · student-link · city) first, then the
practitioner block (handle · practice-since · «про себе» · соцмережі) — the handle leads its block as
the profile's *address*, same reasoning the drum used.

- **No claim-refresh redirect duplicated here.** `SecuritySettingsBody.OnInitializedAsync` redirects
  through `/account/refresh-claims` when the phone-confirmed claim is stale (#5137) — that mechanism stays
  solely there, keyed to phone state this component never reads. The account-key hard gate forces the
  active category to `security` while it holds (page-canon §5a), so anyone who needs that refresh is
  routed through the page that performs it before this category is ever reachable.

## Avatar and the full public URL (#7059)

**Reverses the avatar half of #2324/E3.** #2324 left the avatar editable only on the Profile hero; the owner's
epic #6941 principle — a person's profile fields edit in exactly one place, settings — now covers the photo
too (page spec «Профіль» row: «імʼя, фото, локація, соцмережі»). The Profile hero keeps *showing* the avatar and
keeps its inline control until the Profile spec drops it; two entry points write the same person-level
field (`IPersonAvatarClient`), so they cannot diverge. **The gallery does not move** — it is unreachable
from this body by construction (no gallery component, no link into the drum).

Mockup: [`./mockup.html`](./mockup.html).

- **Avatar row — first row of the body, for every role** (the avatar is person-level — `FlowOSUser.AvatarRef`,
  not a facet field — so a pure student sees it as a practitioner does). The trigger IS the photo (the
  `StudioSettingsBody` logo / `Profile` avatar pattern, #2933/#4086): a `FlowUpload` with `TriggerContent`,
  `CropShape.Square` (1:1 bytes, round mask — round is a mask, not a crop), 56 px, ≥ 44 px hit area, spinner veil while busy. Empty state = the person's initial on
  a paper disc. A quiet «Прибрати» text key (44 px hit area, same as the studio logo's) renders only when a
  photo exists and returns to the initial disc.
- **Real upload, same refusals as the hero:** an oversized crop → `ProfileSocial.AvatarTooLarge`, an
  undecodable file → `ProfileSocial.AvatarUnsupported`, a domain rejection in the user's words, anything
  else contained as `Common.UnexpectedError` (a bare `return` is indistinguishable from a dead button —
  #2492/#2666). Success reports through the group-level `flow-inline-message` («Збережено»).
- **Full public URL + copy — practitioner block, directly under the handle field.** A read-only row shows
  the complete address with scheme, `https://<host>/p/<slug>`, in the field's own typography so it reads as
  the value of the handle above it, with a trailing 44 px copy key (`FlowIcon link` → `check` for ~2 s, polite
  live region «Скопійовано» — the same idiom as `SocialLinks`, which shares `social-links.js`'s `copyText`).
  It follows the **committed** handle (`_originalSlug`), never the half-typed one: copying a URL that does not
  resolve yet would be worse than no copy key. The handle's own hint keeps its `<host>/p/` prefix. Absent when
  the actor has no practitioner profile.
- **No facet leak, both directions.** The practitioner block (handle · URL · practice-since · «про себе» ·
  соцмережі) renders only when a practitioner profile exists; the student-only `SocialMediaLink` row renders
  only when the host page passes `ShowSocialMediaLink` (Student active facet, #4789). A pure student never
  sees teacher fields and a teacher-only account never sees the student link — asserted in
  `PersonalInfoSettingsBodyTests`.

## What stayed in Безпека, and why

Phone, Email, Password and linked providers are **authenticators or credential mechanics**, not identity
metadata — Phone *is* the account key (DEC-116/DEC-117); Email is a named reserve authenticator; Password
and provider links are literally the sign-in surface. None of it moved. See
[`SecuritySettingsBody`](../SecuritySettingsBody/spec.md) for what remains there and why.

## Composition

- **Composes:** [`PlaceSuggestField`](../PlaceSuggestField/spec.md) (the city row, #5602).
- **Composed by:** the unified [`SettingsPage.razor`](../../pages/settings/spec.md) as the `profile`
  category (#6951 collapsed the three legacy `/me|/practitioner|/admin/settings` rings into it;
  `ShowSocialMediaLink` is passed `true` only in the Student active facet, #4789).
- **Supersedes:** the "Personal info" section of `SecuritySettingsBody` (#3887/#4718/#4789); the city
  row supersedes `Profile`'s retired inline hero editor and `ProfileBioEditBody`'s «Основне» city field
  (#5602); the practitioner block (#6958) supersedes `ProfileBioEditBody` and `ProfileSocialLinksEditBody`
  outright — both deleted, their «Основне»/«Соцмережі» editing folded into this body's instant-apply
  rows; `ProfileGalleryEditBody` (gallery) stays on `/practitioner/profile/edit`. The avatar row (#7059)
supersedes the avatar-edit half of #2324/E3 and of #6958's «avatar stays on the profile page» note.

## Discrepancies / backlog

- The legacy native-POST door `/account/update-display-name` was deleted in this same change (#5323) —
  it had no caller (instant-apply since #4718) and its hardcoded `?active=security` redirect target would
  have silently misdirected once this category existed. `/account/update-phone-number` has the identical
  shape (unreachable, same wrong hardcoded target) but Phone isn't moving, so it is untouched — flagged
  only so it isn't mistaken for something this change caused.
- A separate, smaller bug noticed in the same area and deliberately **not** fixed here:
  `SecuritySettings.ChangeEmailNeedsPassword` («Поштою ви входите в акаунт, тому для її зміни потрібен
  пароль») is a #5154 leftover — email hasn't been the login identifier since DEC-116/DEC-117 moved that
  to phone. Copy-only fix, unrelated to this structural split; tracked separately.
