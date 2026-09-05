# Content page editor (`/practitioner/content/{Id}`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/content/{Id:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/EditPlatformContentPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Archetype** | Tenant-Mobile/Desktop — editing surface (contextual dock + block editor) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | none dedicated — closest analog is the admin content editor pattern |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Full editor for one content page: title/slug metadata, a block-based body editor, collapsible SEO fields, and publish lifecycle (Publish / Unpublish / Archive). The canonical "editing-surface = drum + contextual dock + Guide" pattern from page-canon §0–§4a.

> Same #1867 rebuild caveat as `/practitioner/content` and `/practitioner/content/new` — this documents current behaviour.

## Component inventory

`FlowIcon` (back, link, save, publish, unpublished, archive) · `FlowField`/`FlowInput` (title/slug/meta fields) · `ContentBlockEditor` (the block drum) · `OgImagePicker` (#4846, own canon at `../../../../components/OgImagePicker/spec.md`) directly under the OG image `FlowLineField` · `SeoPreviewCard` (#4848, own canon at `../../../../components/SeoPreviewCard/spec.md`) inside the SEO disclosure · `FlowButton` (Unpublish/Archive secondary actions) · the **shell** `FlowDock`, driven through `ShellDockState` (Закрити · Guide (disabled) · Save/Publish) — the page draws no dock of its own (#5122).

## Behaviour

Loads the page by `Id`; `Guide` dock key is present but disabled ("coming soon"); it is a `DockKey` with `Enabled: false`, carried by the shell dock like the other two. Editing the slug shows a live warning that the public URL will change. The primary dock action is state-dependent: "Зберегти" (submits the meta form) when already `Published`, "Опублікувати" (save-then-publish) otherwise. Secondary actions (Unpublish/Archive) appear conditionally based on current status. SEO fields (meta title/description/OG image) are inside a native `<details>` disclosure, collapsed by default.

## SEO preview (#4848)

Below the three raw SEO `FlowLineField`s, inside the same `<details>` disclosure, a `SeoPreviewCard` reflects the same bound model fields **plus the editor's own `_blocks` (#4845)** — same component, same placement pattern as `/admin/content/{Id}` (`../../../admin/content/[Id]/spec.md` §SEO preview). One difference from the admin route: the practitioner route already resolves its own actor slug (`_actorSlug`, via `IPractitionerClient.GetOwnProfileAsync` — the same value the slug-display row above uses for `/p/{actorSlug}/pages/{slug}`), so it is passed as the component's `PathSegment` and the URL breadcrumb shows the real actor slug instead of the "slug not available" placeholder the admin route falls back to. The fallback-logic mismatch this preview used to inherit on this route — its contract verified against the admin/tenant public page, not `PlatformContentPublicPage.razor` — is **closed by #4845**: `SeoPreviewCard`, this route's public page, and the tenant sibling all call the same `SeoMetadata.Effective`.

Same three `EditContent.*Placeholder` resx strings render as each field's `Hint` caption here too (#4844) — this route reuses the identical `EditContent.MetaTitle`/`MetaDescription`/`OgImageUrl` labels and their `*Placeholder` help text from `AdminResource`, so the fix landed on both editors in one change (`../../../admin/content/[Id]/spec.md` §SEO preview has the full rationale).

Same `MaxLength`/`CounterThreshold` pair on all three fields too (#4847), landed on both editors together — see `../../../admin/content/[Id]/spec.md`'s SEO preview section for the values and rationale (`FlowLineField`'s own canon has the component-level behaviour).

Same `OgImagePicker` (#4846) directly under the OG image field, landed on both editors together — see `../../../admin/content/[Id]/spec.md`'s SEO preview section for the full rationale. One difference: upload here goes through `PlatformContentAdminClient.UploadOgImageAsync`, `MediaScope.ForPlatform(actorId)` — platform content pages have no tenant to scope to, and platform-scoped media is already policy-readable by any authenticated caller (same scope `PersonAvatarClient` uses for the avatar).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden (actor unresolved) | `ch-state` panel, "Practitioner account could not be resolved" + back link |
| initial loading | `ch-state` with `aria-busy`, plain "Loading…" text |
| not found / no access | `ch-state` panel, "does not exist or you do not have access" + back link |
| validation failure | `ValidationMessage` under Title/Slug |
| mutation failure (domain) | Inline message via `MessageClass` (error variant), localized through `DomainErrorLocalizer` |
| mutation success | Same inline message slot (success variant) — "Збережено." / "Опубліковано." / etc., page stays open |
| mutating in-flight | The shell dock's primary key relabels and disables (`DockKey.Enabled`); secondary actions disable too |

## Discrepancies / backlog

- ~~**Contextual dock is hand-rolled** (`ch-dock` div with plain `<button>`s), not built on `FlowPlate`/`FlowDock` — does not yet reflect the ratified button/dock interaction language. Worth a follow-up once `FlowDock` lands.~~ **RESOLVED (#5122)** — the page hands its keys to `ShellDockState` and `FlowDock` renders them, so the editor surface has ONE dock. The follow-up this bullet asked for was overdue in a way the bullet did not convey: the shell dock never stopped rendering the three nav keys underneath the hand-rolled one, so both were on screen at once and the floating second dock covered the block being edited. A backlog note that reads as a styling debt can be describing a live defect.
- **The primary key no longer submits the form natively.** It was `<button type="submit" form="ch-meta">`; a `DockKey` is a click handler, so each page holds its own `EditContext` and calls `Validate()` before saving. Any new dock key that writes must do **three** things the submit button gave for free: validate, guard against re-entry, and call `StateHasChanged()`. The third is the one that bites — a dock key fires outside the page's event context (`FlowDock` owns the event), so a publish can succeed against the database while nothing on screen moves, and the key still offers to publish an already-published page. `CreateClientPage.razor` and `EventDetail.razor` carry the same note.
- **Implicit submission needs a submit button in the form.** With the dock key living outside `#ch-meta`, pressing Enter in a field submitted nothing until a visually-hidden `type="submit"` was put back.
- ~~`ContentBlockEditor` uses a raw `<textarea>` for Markdown blocks — no `FlowTextarea` primitive exists yet (component-consolidation gap B3, #1882).~~ **RESOLVED (#2202)** — `FlowTextarea` exists (`Components/Shared/FlowTextarea.razor`) and `ContentBlockEditor.razor:47` uses it for the rich-text block (canon-rot sweep #2449).
- Guide key is present but permanently disabled — dead affordance until the Guide feature ships; consider hiding rather than showing a disabled, unexplained key. It was carried through the #5122 move unchanged **on purpose**: retiring a key is a product decision, not a side effect of moving where it is drawn. Its label is #5117's subject.
