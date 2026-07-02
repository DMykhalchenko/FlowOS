# Practitioner content hub (`/practitioner/content`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/content` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/PractitionerContentHubPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Archetype** | Admin-style (list → detail), Tenant-Desktop |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | none dedicated — admin `content-hub`-style list pattern |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The practitioner's own content-page list (public profile pages, per `p/{ActorSlug}/pages/{PageSlug}`). Table of the actor's pages with title/slug/status/updated, entry points to create (`/practitioner/content/new`) and edit (`/practitioner/content/{Id}`) each row.

> **Planned rebuild:** FlowOS#1867 ("[Feature] practitioner Content Hub — rebuild to parity") is an open Feature tracking a rebuild of this exact surface (dual-language editor, no lifecycle actions on this list today per that issue's title). This spec documents the **current** implementation as a blueprint of what exists — not the #1867 rebuild target. Keep the two in sync; don't let this spec silently drift from what #1867 ships.

## Component inventory

`FlowButton` (New page, per-row Edit ghost) · plain `<table class="flow-table">` — no `FlowDataGrid`/`FlowFeedItem` projection.

## Behaviour

Loads up to 50 of the actor's content pages on init. Each row's status renders via a `flow-status-badge-{status}` class (lowercased raw status string, not localized). "New page" is disabled while the actor can't be resolved.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | `flow-panel` with `aria-busy` + "Loading…" plain text (no skeleton) |
| forbidden (actor unresolved) | Dedicated `flow-state-panel` with "Complete your profile first" — a soft in-page state, not a redirect to `/error/403` |
| empty data | `flow-state-panel` "No content yet. Create your first page." |
| populated | `flow-table` rows |

## Discrepancies / backlog

- Status badges use the raw C# status string directly as both the CSS class suffix and the display text (`@item.Status`) — no localization, unlike other admin-style lists.
- "Actor unresolved" is handled as an in-page soft state rather than the shell's `/error/403`, which is inconsistent with how most other gated pages in this facet behave (page-level `[Authorize]` + policy normally produces the shell 403, not a custom in-page message) — worth confirming this divergence is intentional.
- No pagination beyond the first 50 pages; no explicit control if an actor has more.
