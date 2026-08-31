# SeoPreviewCard — spec

| field | value |
|---|---|
| **Type** | `SeoPreviewCard` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SeoPreviewCard.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §7 "Content Hub management" · TRC-CONTENT-HUB-001 |
| **Vocabulary** | *(read-only display primitive — not a form control)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | **ratified** (this pass, #2270) |

A read-only reflection of a Content Hub page's SEO fields: how the page will render in (a) a Google-style search result and (b) a social/share card. Reflects already-bound field values when a field **commits** (blur / Enter / tab-away) — `FlowLineField` binds on the `onchange` event, not `oninput` (`FlowLineField.razor`'s own comment states this is deliberate, not per-keystroke), so the preview updates on commit, not on every keystroke. No separate "preview" trigger; Blazor's own re-render on the bound value changing is the mechanism.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Title` | `string` (required) | — | The page's own title — the fallback when no meta override is set. |
| `MetaTitle` | `string?` | `null` | SEO title override. |
| `MetaDescription` | `string?` | `null` | SEO description override. |
| `OgImageUrl` | `string?` | `null` | Social-share image URL. No fallback image — an empty state renders instead. |
| `Slug` | `string` (required) | — | The page's own slug, shown in the search-result URL line. |
| `Host` | `string` | `""` | The origin to display in the URL line / share-card host strip (e.g. `Nav.BaseUri` trimmed). |
| `PathSegment` | `string?` | `null` | The middle URL-breadcrumb segment. `null` renders the localized "slug not available" placeholder (the admin route's case); a caller that has a real value — e.g. the practitioner route's own actor slug (#4848) — passes it and the real value renders instead. |

## Behaviour

- **Updates on field commit (blur/Enter), not per-keystroke** — inherited from `FlowLineField`'s own `onchange` binding; there is no debounce or separate refresh trigger of this component's own.
- **Fallback logic mirrors `PublicContentPage.razor`'s own `HeadContent` block exactly** (verified against that page's code, not assumed): effective title = `MetaTitle` if non-empty, else `Title`; effective description = `MetaDescription` if non-empty, else `Title` — **not** a rich-text block excerpt. `OgImageUrl` has no fallback: absent → an empty-state placeholder (`FlowIcon Name="image"`), never a stand-in stock image.
- **The URL line's tenant-slug segment is a placeholder**, not a real value — `IContentAdminClient`/`ContentPageDto` carry no tenant-slug field today (verified: neither the client interface nor the DTO expose it), so a fully accurate `/pages/{tenant-slug}/{slug}` URL cannot be rendered without a new query. Shown as an italicized, `title`-attributed placeholder token instead of a wrong or silently-omitted value. See Discrepancies.
- Both preview blocks (search result, share card) always render together — there is no toggle between them; the author sees both forms at once.

## Composition

- **Composed by:** `EditContentPage.razor` (`/admin/content/{Id}`), inside the existing `SEO metadata (optional)` `<details>` disclosure, directly below the three raw `FlowLineField`s it reflects; and `EditPlatformContentPage.razor` (`/practitioner/content/{Id}`, #4848), same placement, with `PathSegment` bound to the practitioner's own resolved `_actorSlug` since that route already has it (unlike the admin route — see the next Discrepancy).
- **Composes:** `FlowIcon` (empty-image placeholder only).

## Discrepancies / backlog

- **Tenant-slug placeholder, not a real value — admin route only.** Making the admin route's URL line fully accurate needs a small new query surfacing the tenant's own `Slug` (`Tenant.Slug` exists domain-side, `src/Modules/Platform/FlowOS.Modules.Platform.Domain/Tenants/Tenant.cs:14`, but nothing threads it to the Web admin layer today) — deliberately not added here, since #2270's own scope explicitly expected "no domain/command/query change... pure UI read of the already-bound edit model," and this preview's core value (title/description fallback correctness) doesn't depend on it. Tracked separately if the placeholder proves confusing in practice. The practitioner route does not share this limit — it already resolves its own actor slug for the on-page URL row (`EditPlatformContentPage.razor`'s `_actorSlug`, via `IPractitionerClient.GetOwnProfileAsync`) — so it passes `PathSegment` and shows the real value instead of the placeholder (#4848).
- ~~**The practitioner route's real public consumer, `PlatformContentPublicPage.razor`, does not match this component's stated fallback contract**~~ — **closed by #4843.** That route now renders the head block this card previews: effective title/description with `IsNullOrWhiteSpace` absence, `og:image` whenever `OgImageUrl` is set, plus `og:url`, `twitter:*` and a canonical link. The remaining mismatch is on the *other* consumer, `PublicContentPage.razor` (the tenant route this card's contract was originally verified against): it resolves absence with `??`, so a field typed into and then cleared is `""` there and renders an empty description while this preview correctly shows the `Title` fallback. Tracked as #4865.
- **`/admin/content/new` has no SEO fields at all** (`CreateContentPage.razor` binds only `Title`/`Slug`; `CreatePageWithBlocksAsync` takes no `metaTitle`/`metaDescription`/`ogImageUrl` parameters) — SEO metadata is edit-only today, set after the page's first save. `SeoPreviewCard` is therefore composed only by `EditContentPage`, not `CreateContentPage`, despite #2270's original text naming both routes. Whether Create should gain SEO fields upfront (and this preview along with them) is a separate, out-of-scope product question.
