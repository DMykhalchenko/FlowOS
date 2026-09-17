# PersonalInfoSettingsBody — spec

| field | value |
|---|---|
| **Type** | `PersonalInfoSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/PersonalInfoSettingsBody.razor` |
| **Canon** | page-canon §5a (settings row-law) |
| **Category** | id `personalInfo`, label `Settings.Section.PersonalInfo` («Особисті дані» / "Personal info" — the same value `SecuritySettingsBody`'s own section header used to render, reused under a new key) |
| **Status** | live — split out of `SecuritySettingsBody` (#5323) |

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
- **No claim-refresh redirect duplicated here.** `SecuritySettingsBody.OnInitializedAsync` redirects
  through `/account/refresh-claims` when the phone-confirmed claim is stale (#5137) — that mechanism stays
  solely there, keyed to phone state this component never reads. The account-key hard gate forces the
  active category to `security` while it holds (page-canon §5a), so anyone who needs that refresh is
  routed through the page that performs it before this category is ever reachable.

## What stayed in Безпека, and why

Phone, Email, Password and linked providers are **authenticators or credential mechanics**, not identity
metadata — Phone *is* the account key (DEC-116/DEC-117); Email is a named reserve authenticator; Password
and provider links are literally the sign-in surface. None of it moved. See
[`SecuritySettingsBody`](../SecuritySettingsBody/spec.md) for what remains there and why.

## Composition

- **Composes:** [`PlaceSuggestField`](../PlaceSuggestField/spec.md) (the city row, #5602).
- **Composed by:** `Practitioner/SettingsPage.razor`, `Student/SettingsPage.razor` (with
  `ShowSocialMediaLink="true"`), `Admin/Settings/SettingsPage.razor` — the same three hosts
  `SecuritySettingsBody` serves, immediately after the `security` category in each page's ring.
- **Supersedes:** the "Personal info" section of `SecuritySettingsBody` (#3887/#4718/#4789); the city
  row supersedes `Profile`'s retired inline hero editor and `ProfileBioEditBody`'s «Основне» city field
  (#5602).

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
