# Notifications and Communication Preferences UX

Trace IDs: TRC-NOTIFICATIONS-001
Related: #334

## Purpose

Define the unified notification center and communication-preference experience across Web, Email, and Telegram. The delivery pipeline, channels, reliability, and preference model are authoritative in `docs/architecture/notification-architecture.md`; this document specifies the **UX** over them — taxonomy presentation, the in-app center, the preference matrix, quiet hours, digests, read/unread, and opt-out.

## Contract Boundary

- The UI reflects notification and preference state from application/API contracts; it never decides delivery itself (the pipeline does — see notification-architecture.md).
- A notification is one logical event that may surface on multiple channels; the UI presents it consistently, not as duplicates per channel.
- Transactional/critical notifications are never fully opt-out-able; marketing is opt-in only (consent owned by `docs/ui/blueprints/privacy-consent-legal-ux.md`).

## Taxonomy & Priority (presentation)

| Category | Examples | Default channels | Opt-out |
|---|---|---|---|
| Transactional | booking confirmation, payment receipt, password reset | in-app + email | no |
| Operational | waitlist promotion, schedule change, reminders | in-app + chosen | per-category |
| Marketing | promotions, news | chosen | opt-in only |

| Priority | Treatment |
|---|---|
| Critical | Delivered immediately on all enabled channels; bypasses quiet hours; prominent in-app. |
| Normal | Standard delivery; respects quiet hours and preferences. |
| Low | Eligible for digest batching. |

## Notification Center (in-app)

- A header entry point (bell) shows an unread count; opening it reveals the center.
- The center lists notifications newest-first, grouped by day, each showing category, source, and time; items deep-link to the originating record.
- Read/unread: items mark read on open or via an explicit control; "mark all read" is available; unread count reconciles from server state, not guessed locally (per `docs/ui/contracts/data-access-patterns.md`).
- Empty, loading, and error states follow `docs/ui/contracts/frontend-architecture-and-client-experience.md`. Transient confirmations use toasts; the center is the durable record (toast vs center is not the same surface).

## Channels & Cross-Channel

- Channels: in-app (Web), Email, Telegram, and future channels — set owned by notification-architecture.md.
- A user's channel availability depends on what they've connected (e.g. Telegram link, per `docs/ui/blueprints/cross-channel-experience.md` and `docs/ui/blueprints/telegram-experience.md`).
- The same notification reads consistently across Web and Telegram; deep links resolve to the right surface per channel.

## Communication Preferences

- A preference center (in account settings, per `docs/ui/blueprints/settings-ux.md`) presents a **category × channel** matrix: for each operational/marketing category the user enables/disables each channel.
- Transactional categories are shown as always-on (not editable off) for transparency.
- Every change records a timestamp; marketing toggles are consent events (`privacy-consent-legal-ux.md`).
- Each outbound message carries a one-tap path back to the relevant preference.

## Quiet Hours

- The user sets a quiet-hours window (with timezone); during it, normal/low notifications are deferred (queued and delivered after, or rolled into a digest) while critical notifications still deliver.
- Quiet hours never suppress the durable in-app record — they affect push/email/Telegram timing, not whether the item appears in the center.

## Digest Behavior

- Low-priority and opted-in operational notifications can batch into a periodic digest (e.g. daily) on email/Telegram instead of individual messages.
- The digest cadence is a user preference; critical/transactional items are never held for a digest.

## Subscription & Opt-Out Rules

- Granular opt-out per operational category and channel; one-click unsubscribe from marketing lands on the preference center (no dark patterns — per `design-policy.md`).
- Opting out of a channel never drops transactional/critical delivery on the remaining required channel.

## Tenant-Level Defaults

- A studio sets tenant defaults (which operational categories are on, default channels, default quiet hours) within the rules above; the user can override their own preferences (StudioOwner/Admin manage defaults per the role table in `settings-ux.md`).

## Audit & Reliability

- Delivery attempts and outcomes (sent, failed, retried) are recorded for reliability and support, per notification-architecture.md (Reliability); the in-app center reflects state, the audit is authoritative.

## Follow-Up Implementation Tasks

- Build the in-app notification center (bell + unread count + grouped list + read/mark-all + deep links).
- Build the preference center (category × channel matrix, quiet hours, digest cadence) in account settings.
- Wire channel availability to connected accounts (Telegram); honor critical bypass of quiet hours.
- Surface tenant-level defaults for StudioOwner/Admin.

## References

- `docs/architecture/notification-architecture.md`
- `docs/architecture/domain/notification-pipeline-blueprint.md`
- `docs/ui/blueprints/cross-channel-experience.md`
- `docs/ui/blueprints/telegram-experience.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/contracts/data-access-patterns.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
