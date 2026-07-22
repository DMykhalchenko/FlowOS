# Content Engagement Experience (Feed, Blogs, Articles)

Trace IDs: TRC-CONTENT-HUB-001
Related: #353

## Purpose

Define the educational/editorial engagement layer on top of the content hub: a news feed, instructor blogs, articles, announcements, featured content, categorization, scheduled publishing, and distribution. The content-page admin/editor, instructor presentation, public site IA, and slug/URL model are owned by `docs/ui/pages/admin/content/spec.md` and the publish lifecycle by `docs/architecture/domain/content-hub-blueprint.md`; this document composes them and adds the feed/blog/distribution UX. Low priority (P3).

## Content Types

- **Article / blog post** — instructor- or studio-authored educational content (reuses the ContentPage publish lifecycle from `content-hub-blueprint.md`).
- **News / announcement** — short studio updates.
- **Featured content** — a curated highlight surfaced on the storefront/feed.
- Each item carries categories and tags for browsing and recommendation; an author (instructor/studio) and a visibility (public vs tenant-member).

## News Feed Experience

- A reverse-chronological feed (public on the storefront, member feed in-app) of published articles/news/announcements, filterable by category/tag and author.
- Feed items deep-link to the full content page (slug per `content-hub-ux-blueprint.md`); empty/loading/error states per `frontend-architecture-and-client-experience.md`.

## Instructor Blogs

- An instructor has a blog view = their authored, published content, linked from their profile (`content-hub-ux-blueprint.md` instructor pages); authorship is attributable and respects the instructor's role permissions.

## Categories, Tags & Recommendations

- Studio-managed categories + free tags drive browsing; recommendations are descriptive (related by category/tag/author), not an opaque algorithm — the AI recommendation layer (if enabled) follows `ai-capability-strategy.md` (advisory, auditable).

## Scheduled Publishing

- Authors can schedule publish (and unpublish) times; scheduling drives the publish lifecycle state (`content-hub-blueprint.md`); drafts are never publicly visible.

## Distribution

- **Content notifications:** new published content can notify subscribed members via the notification pipeline (`notifications-ux.md`), respecting preferences/quiet hours/opt-out.
- **Telegram distribution** and **email digest** are channels for content delivery (`cross-channel-experience.md`, `telegram-experience.md`); a digest batches recent content per the notification digest rules — never spam.

## Visibility

- Each item is public (indexable on the storefront, SEO per `seo-analytics-attribution.md`) or tenant-member-only; visibility is server-enforced and tenant-scoped (never cross-tenant).

## Follow-Up Implementation Tasks

- Add article/news/announcement types + categories/tags over the ContentPage lifecycle.
- Build the public + member news feed and instructor blog views.
- Add scheduled publish/unpublish and content notifications + Telegram/email digest distribution.
- Add category/tag browsing and related-content recommendations.

## References

- `docs/ui/pages/admin/content/spec.md`
- `docs/architecture/domain/content-hub-blueprint.md`
- `docs/ui/public-storefront-discovery-ux.md`
- `docs/ui/notifications-ux.md`
- `docs/architecture/seo-analytics-attribution.md`
- `docs/architecture/ai-capability-strategy.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
