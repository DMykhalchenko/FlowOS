# Create content page (`/admin/content/new`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/content/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Content/CreateContentPage.razor` |
| **Layout** | AdminDisciplineGateLayout (nests `MainLayout` — see `../../notifications/spec.md` Discrepancies) |
| **Auth** | gate / auth |
| **Archetype** | Admin — see [`../../../../archetypes.md`](../../../../archetypes.md) |
| **Mockup** | removed (#10828 layer 6) — the board is the only visual source, see [`board-index.md`](../../../../redesign/board-index.md) |
| **Эталон** | TRC-CONTENT-HUB-001 |
| **Status** | washi-done — this pass |

## Purpose

Creates a new `ContentPage` (title + slug + Markdown/rich-text blocks) for the tenant's Content Hub, then redirects to the list on success. The sibling list page (`/admin/content`) already has its own (pre-existing, partial) spec at `../spec.md` — not touched by this pass; this covers only the create form.

## Component inventory

`FlowCreatePanel` (title + "back to list" chrome, `ParentHref="/admin/content"`) · `EditForm` + `DataAnnotationsValidator` · `FlowForm` / `FlowField` / `FlowInput` (Title, Slug) · `ContentBlockEditor` (the page's content blocks — starts pre-seeded with one `RichText` block) · `FlowButton` (submit, icon `add`).

## Behaviour

Client-side validation on `Title`/`Slug` (`[Required]`, max-length) via `DataAnnotationsValidator`; on valid submit, calls `CreatePageWithBlocksAsync` and navigates to `/admin/content` on success. Domain errors (`content.slug_invalid`, `content.slug_taken`, etc. — see `../spec.md` §Domain grounding) are localized via `DomainErrorLocalizer` and shown inline; the form is **not** cleared or navigated away from on failure, so the author doesn't lose their work.

## Live preview card from 1024 px (D52-M2, #9665 layer 5)

The form is column 760 plus a reduced preview of the page at its right (the `Summary` slot of `FlowCreatePanel`; content `ContentPagePreview`, 360–420 px); below 1024 px there is no card. The card shows the page's name (grey «Нова сторінка» until typed), its address as `…/<slug>` (the owner part of the public path is elided: `/pages/<studio>/<slug>` for a space, `/p/<profile>/pages/<slug>` for a practitioner), the first three blocks that have something in them — a heading as a bold line, a text block as its first words without Markdown marks, a CTA as its label, a media block as its type in grey — and the note «Так сторінка виглядатиме на публічному сайті.» It is a preview of the CONTENT, not a rendering of the public template: no board draws the page itself. It follows every edit, including block edits (`ContentBlockEditor.BlocksChanged`). The Forbidden state has no card.

## Required states (page-canon §8)

| State | Trigger | Behaviour in code |
|---|---|---|
| forbidden | Tenant claim doesn't resolve | `flow-state-panel[role=alert]`, access-unavailable copy — form isn't rendered at all. |
| ready | Default | Empty form, one seeded `RichText` block. |
| validation failure (client) | `Title`/`Slug` empty or over max-length | Per-field `ValidationMessage`; submit blocked by `EditForm`. |
| validation failure (server) | `CreatePageWithBlocksAsync` throws `InvalidOperationException` (`content.slug_taken` etc.) | Inline error message via `DomainErrorLocalizer`; form stays filled and editable, no navigation. The message is brought to the middle of the view (`FlowRevealedMessage`), so the dock on a phone does not cover it (#13490). |
| mutation success | Command succeeds | Immediate `NavigationManager.NavigateTo("/admin/content")` — no intermediate success toast/confirmation on this page (the confirmation is implicitly "you're back on the list"). |
| submitting | `_isLoading` | Submit button text swaps to "Creating…" and disables; no field-level lock, no skeleton. |

## Discrepancies / backlog

- **No skeleton/loading state** before the form itself appears — it's always immediately interactive (there's nothing to fetch before creating). Consistent with the rest of the facet's "no skeletons" gap in the sense that submitting state is button-text-only, no broader loading affordance.
- **No success confirmation before navigating away** — success is communicated only by landing back on `/admin/content`, not by an inline "page created" message first. Page-canon §8's "mutation success" guidance (confirm inline or via toast) is only partially met — arguably the navigation itself functions as the confirmation, but there's no toast if the author wants a beat to notice it worked.
- Reuses the same `MainLayout`-vs-archetypes.md-sidebar drift documented once in `../../notifications/spec.md`.
