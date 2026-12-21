# OgImagePicker — spec

| field | value |
|---|---|
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/OgImagePicker.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a (editing surface, no bespoke layout) |
| **Board** | `canvas/SpacePage.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | new (#4846) |

## Why this exists

`EditContentPage.razor` (`/admin/content/{Id}`) and `EditPlatformContentPage.razor`
(`/practitioner/content/{Id}`) both had `OgImageUrl` as a bare free-text `FlowLineField` — the host
had to produce an absolute URL by hand for a product that already runs an R2-backed media store
(`docs/architecture/media-capability.md`) and already lets the same host attach images to `Image`/
`Gallery` blocks two fields above. This gives the host two additional ways to fill the field without
leaving the editor, alongside the existing manual URL entry (kept as the fallback for an
externally-hosted asset).

## What it is, and is not

It is a small **addendum row**, rendered directly under the existing `OgImageUrl` `FlowLineField`
inside the SEO `<details>` disclosure — not a dialog, not a second form, not a media library browser.
There is no `MediaAsset` index in this product (media-capability.md "MVP limitations"), so there is no
way to browse *all* previously-uploaded media; the picker offers exactly two things:

1. **Existing** — thumbnails of the images already referenced by *this page's own* `Image`/`Gallery`
   blocks (`ContentBlockEditorItem.ImageMediaRef` / `GalleryItems[].MediaRef`) that look like an
   app-served ref (`/media/{ref}`, not an arbitrary external URL). Clicking one sets `OgImageUrl` to
   that ref — no upload, no round trip.
2. **Upload new** — a `FlowUpload` trigger (component-canon's one upload control, `../FlowUpload/spec.md`)
   that uploads a new image and sets `OgImageUrl` to the resulting `/media/{ref}` URL.

The manual URL `FlowLineField` above it is untouched and stays the authority for the field's value —
the picker only ever writes into it, the same as picking a suggestion.

## Parameters

| parameter | type | note |
|---|---|---|
| `SelectedValue` | `string?` | the current `OgImageUrl`, so a matching existing thumbnail can render selected |
| `ExistingRefs` | `IReadOnlyList<string>` | the page's own `/media/{ref}` refs, computed by the caller from its blocks |
| `OnPick` | `EventCallback<string>` | an existing thumbnail was chosen — the caller sets `OgImageUrl` to the given ref |
| `OnUpload` | `EventCallback<InputFileChangeEventArgs>` | forwarded from `FlowUpload`; the caller owns the actual upload call (media scope differs: tenant-public for the admin editor, platform for the practitioner one — see the two pages) |
| `Uploading` | `bool` | caller's busy state |
| `Error` | `string?` | rendered in place, same shape as every other inline error on these pages |
| `OnTooLarge` | `EventCallback<long>` | forwarded from `FlowUpload` |
| `OnUnsupported` | `EventCallback` | forwarded from `FlowUpload` |
| `Disabled` | `bool` | mirrors the page's own `_isMutating` |

No new domain command exists for this. `OgImageUrl` already persists as a free string via the
existing `UpdatePageWithBlocksAsync`/`UpdatePageAsync` save path — this component only produces the
string before that Save fires, same as typing one in by hand.

## Upload scope

- Admin (`ContentAdminClient.UploadOgImageAsync`) — `MediaScope.ForPublicTenant(tenantId)`, matching
  `StudioSettingsClient`'s logo and `ScheduleAdminClient`'s class-cover uploads: the content page (and
  its OG image) can be publicly published, and a social crawler reading `<meta property="og:image">`
  is anonymous, so `ForTenant` (tenant-claim-gated) would 404 for exactly the reader this field exists
  for.
- Practitioner (`PlatformContentAdminClient.UploadOgImageAsync`) — `MediaScope.ForPlatform(actorId)`,
  matching the avatar (`PersonAvatarClient`): platform-scoped media is already policy-readable by any
  authenticated caller, and platform content pages have no tenant to scope to.

## States

Idle (URL field + existing thumbnails, if any + upload trigger) · uploading (`FlowUpload`'s own
uploading affordance, this component's `Uploading` disables the row) · error (inline, client-rejection
vs. server-failure text supplied by the caller, same `DomainErrorLocalizer`/`Common.UnexpectedError`
split every other upload surface on this page uses).

## Discrepancies

- No cross-page media browsing — accepted scope per the "why this exists" section above; adding one
  needs a `MediaAsset` index, which media-capability.md records as not existing yet.
