# Feedback, Reviews, and Satisfaction Experience

Trace IDs: TRC-FEEDBACK-001
Related: #348

## Purpose

Define the post-session feedback and review experience: the request lifecycle triggered by completed sessions, the multi-channel response flows, rating/NPS/satisfaction models, reminders, review moderation, and how feedback feeds gamification and reporting. Delivery, channels, gamification, and reporting are owned by their specs; this document defines the feedback loop UX over them.

## Feedback Request Lifecycle

`completed session/booking → request → respond → store → (moderate) → surface/report`

- A feedback request is triggered by a domain completion event (attendance recorded / booking completed) via the notification pipeline (`notifications-ux.md`); requests respect quiet hours and the user's communication preferences.
- A request has a validity window; one reminder is allowed (capped — no nagging), then it lapses.
- Responses are stored against the session/instructor/service and the responding client (tenant-scoped).

## Channels

- The same logical request can be answered in-app, by Email, or in Telegram (`cross-channel-experience.md`, `telegram-experience.md`); Telegram offers a quick inline rating, email a one-tap deep link, in-app a card. A response on any channel closes the request everywhere (no duplicate asks).

## Rating & Scoring Models

- **Star/numeric rating** per session/service/instructor.
- **NPS-style** periodic question (0–10) for overall satisfaction, separate from per-session ratings.
- **Satisfaction score** aggregates ratings over time per instructor/service/studio.
- Optional free-text comment with the rating; comments are personal data (consent + privacy per `privacy-consent-legal-ux.md`).

## Trainer/Service Feedback

- Feedback is attributable to an instructor and/or service so a studio can see per-instructor and per-service satisfaction; instructors see their own feedback per the role visibility in `reporting-bi-experience.md`.

## Reminders

- At most one reminder per request, within the validity window, on the user's preferred channel; suppressed if already answered or if the user opted out of feedback prompts.

## Review Moderation

- Reviews intended for public display (e.g. on the storefront, `public-storefront-discovery-ux.md`) go through tenant moderation: the studio approves/hides before publication; abusive content can be removed.
- Moderation is auditable; the studio cannot silently edit a client's words — only approve, hide, or respond.

## Gamification Integration

- Completing feedback can grant points/rewards (`gamification` capability, #439) to encourage participation — rewarding the *act* of giving feedback, never paying for positive ratings (integrity).

## Reporting & Analytics Integration

- Satisfaction/NPS/ratings feed the studio reporting experience (`reporting-bi-experience.md`, #347) as trends per instructor/service/period; growth attribution stays separate (`seo-analytics-attribution.md`).

## States & Accessibility

- Request, in-progress, submitted, and expired states follow `frontend-architecture-and-client-experience.md`; rating controls are keyboard/screen-reader operable and never rely on colour alone.

## Follow-Up Implementation Tasks

- Wire completion events to feedback requests through the notification pipeline with quiet-hours/preferences and a single capped reminder.
- Build the in-app/email/Telegram response flows with cross-channel request closure.
- Build rating/NPS/satisfaction capture + aggregation and the moderation queue for public reviews.
- Feed satisfaction into reporting and (optionally) gamification rewards for participation.

## References

- `docs/ui/blueprints/notifications-ux.md`
- `docs/ui/blueprints/cross-channel-experience.md`
- `docs/ui/blueprints/telegram-experience.md`
- `docs/ui/blueprints/reporting-bi-experience.md`
- `docs/ui/blueprints/public-storefront-discovery-ux.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
