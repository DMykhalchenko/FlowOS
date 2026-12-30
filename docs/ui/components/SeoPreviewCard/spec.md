# SeoPreviewCard — spec

| field | value |
|---|---|
| **Type** | `SeoPreviewCard` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/SeoPreviewCard.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §7 "Content Hub management" · TRC-CONTENT-HUB-001 |
| **Vocabulary** | *(read-only display primitive — not a form control)* |
| **Board** | `canvas/SpacePage.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **ratified** (#2270, updated #4845) |

A read-only reflection of a Content Hub page's SEO fields: how the page will render in (a) a Google-style search result and (b) a social/share card. Reflects already-bound field values when a field **commits** (blur / Enter / tab-away) — `FlowLineField` binds on the `onchange` event, not `oninput` (`FlowLineField.razor`'s own comment states this is deliberate, not per-keystroke), so the preview updates on commit, not on every keystroke. No separate "preview" trigger; Blazor's own re-render on the bound value changing is the mechanism.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Title` | `string` (required) | — | The page's own title — the fallback when no meta override is set. |
| `MetaTitle` | `string?` | `null` | SEO title override. |
| `MetaDescription` | `string?` | `null` | SEO description override. |
| `OgImageUrl` | `string?` | `null` | Social-share image URL override. |
| `Blocks` | `IReadOnlyList<ContentBlockEditorItem>?` | `null` | The page's own blocks, as the editor currently holds them — the source for the derived description excerpt and derived image (#4845). |
| `Slug` | `string` (required) | — | The page's own slug, shown in the search-result URL line. |
| `Host` | `string` | `""` | The origin to display in the URL line / share-card host strip (e.g. `Nav.BaseUri` trimmed). |
| `PathSegment` | `string?` | `null` | The middle URL-breadcrumb segment. `null` renders the localized "slug not available" placeholder (the admin route's case); a caller that has a real value — e.g. the practitioner route's own actor slug (#4848) — passes it and the real value renders instead. |

## Behaviour

- **Updates on field commit (blur/Enter), not per-keystroke** — inherited from `FlowLineField`'s own `onchange` binding; there is no debounce or separate refresh trigger of this component's own.
- **Calls `SeoMetadata.Effective` — the same domain method every public route calls — rather than re-implementing the fallback chain (#4845).** A filled field always wins. Blank `MetaTitle` → `Title`. Blank `MetaDescription` → an excerpt of the first `RichText` block that has text, by the blocks' `Order` (#13881; markdown syntax stripped, truncated to `SeoMetadata.DescriptionExcerptMaxLength` at a word boundary), falling back to `Title` only when the page has no text block at all. Blank `OgImageUrl` → the first `Image` block by `Order`, rendered as `/media/{ref}`; when neither an explicit URL nor an image block exists, the platform default share asset (`SocialImage.DefaultPath`) — the share card is never actually imageless.
- **The URL line's tenant-slug segment is a placeholder**, not a real value — `IContentAdminClient`/`ContentPageDto` carry no tenant-slug field today (verified: neither the client interface nor the DTO expose it), so a fully accurate `/pages/{tenant-slug}/{slug}` URL cannot be rendered without a new query. Shown as an italicized placeholder token that names itself («‹слаг студії›») instead of a wrong or silently-omitted value — no `title=`, which a touch device never shows (component-canon §4b, #6289). See Discrepancies.
- Both preview blocks (search result, share card) always render together — there is no toggle between them; the author sees both forms at once.

## Composition

- **Composed by:** `EditContentPage.razor` (`/admin/content/{Id}`), inside the existing `SEO metadata (optional)` `<details>` disclosure, directly below the three raw `FlowLineField`s it reflects, with `Blocks="@_blocks"`; and `EditPlatformContentPage.razor` (`/practitioner/content/{Id}`, #4848), same placement, with `PathSegment` bound to the practitioner's own resolved `_actorSlug` since that route already has it (unlike the admin route — see the next Discrepancy).

## Discrepancies / backlog

- **Tenant-slug placeholder, not a real value — admin route only.** Making the admin route's URL line fully accurate needs a small new query surfacing the tenant's own `Slug` (`Tenant.Slug` exists domain-side, `src/Modules/Platform/FlowOS.Modules.Platform.Domain/Tenants/Tenant.cs:14`, but nothing threads it to the Web admin layer today) — deliberately not added here, since #2270's own scope explicitly expected "no domain/command/query change... pure UI read of the already-bound edit model," and this preview's core value (title/description fallback correctness) doesn't depend on it. Tracked separately if the placeholder proves confusing in practice. The practitioner route does not share this limit — it already resolves its own actor slug for the on-page URL row (`EditPlatformContentPage.razor`'s `_actorSlug`, via `IPractitionerClient.GetOwnProfileAsync`) — so it passes `PathSegment` and shows the real value instead of the placeholder (#4848).
- ~~**The practitioner route's real public consumer, `PlatformContentPublicPage.razor`, does not match this component's stated fallback contract**~~ — **closed by #4843**, and the remaining `PublicContentPage.razor` mismatch (#4865) — closed by #4845: both public routes now consume `PublicContentPageDto`'s already-derived `EffectiveTitle`/`EffectiveDescription`/`EffectiveOgImageUrl`/`EffectiveOgImageMediaRef`, computed by the same `SeoMetadata.Effective` this card calls, so there is exactly one implementation of the fallback chain, not three.
- **`/admin/content/new` has no SEO fields at all** (`CreateContentPage.razor` binds only `Title`/`Slug`; `CreatePageWithBlocksAsync` takes no `metaTitle`/`metaDescription`/`ogImageUrl` parameters) — SEO metadata is edit-only today, set after the page's first save. `SeoPreviewCard` is therefore composed only by `EditContentPage`, not `CreateContentPage`, despite #2270's original text naming both routes. Whether Create should gain SEO fields upfront (and this preview along with them) is a separate, out-of-scope product question.
