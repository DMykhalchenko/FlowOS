# Dock keys by screen — D52-K20 check, 2026-11-17

Trace ID: TRC-UI-DOCK-KEYS-001 · #10629 layer 2/2 · measured, not drawn.

Measured on a local build of `main` at 3a731b67 (the K20 dock), dev-owner (Host), headless Chrome by raw CDP, one pass per width, every parameter-free route of `route-registry.md` (131 of 168; routes with `{…}` need a record and are not in this table). «dock N» = visible cells of the navigation dock; «(four)» = the dock is in its four-cell mode (the page has «Дії»); «ctx» = a contextual dock (page keys instead of navigation); «row ar--one:1» = an ActionRow of one key, etc. At 1440 the same keys are drawn as the left rail, so the counts there are the rail's.

Limits: a local seed with one account, so a screen that shows different keys to another role or state is not covered; routes that redirect are listed under the route that was asked for.

## Shapes (at 390)

- dock 3: 48 routes
- dock 0: 44 routes
- dock 4(four): 26 routes
- dock 0; row ar--dock+ar--two:2; ctx: 11 routes
- dock 0; row ar--dock:3; ctx: 1 routes
- dock 0; row ar--dock+ar--one:1; ctx: 1 routes

## Table

| Route | 360 | 390 | 1440 |
|---|---|---|---|
| `/` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/account/complete-facebook-signup-form` | dock 0 | dock 0 | dock 0 |
| `/account/complete-phone-signup-form` | dock 0 | dock 0 | dock 0 |
| `/account/forgot-password` | dock 0 | dock 0 | dock 0 |
| `/account/phone-claim` | dock 0 | dock 0 | dock 0 |
| `/account/register` | dock 0 | dock 0 | dock 0 |
| `/account/reset-password` | dock 0 | dock 0 | dock 0 |
| `/account/settings` | dock 3 | dock 3 | dock 3 |
| `/account/settings/security` | dock 3 | dock 3 | dock 3 |
| `/account/sign-in` | dock 0 | dock 0 | dock 0 |
| `/account/sign-out` | dock 0 | dock 0 | dock 0 |
| `/account/telegram-signin/waiting` | dock 0 | dock 0 | dock 0 |
| `/account/tenant-unavailable` | dock 0 | dock 0 | dock 0 |
| `/account/verify-email` | dock 0 | dock 0 | dock 0 |
| `/activate` | dock 3 | dock 3 | dock 3 |
| `/admin` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/analytics` | dock 3 | dock 3 | dock 3 |
| `/admin/attendance` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/bookings` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/bookings/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/admin/bookings/waitlist` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/content` | dock 3 | dock 3 | dock 3 |
| `/admin/content/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/admin/crm` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/crm/import` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/crm/new` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/demand` | dock 3 | dock 3 | dock 3 |
| `/admin/gamification` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/learning-paths` | dock 3 | dock 3 | dock 3 |
| `/admin/learning-paths/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/admin/memberships` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/memberships/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/admin/memberships/plans` | dock 3 | dock 3 | dock 3 |
| `/admin/memberships/plans/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/admin/notifications` | dock 3 | dock 3 | dock 3 |
| `/admin/payments` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/payments/checkout` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/admin/practitioners` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/schedule` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/schedule/import` | dock 3 | dock 3 | dock 3 |
| `/admin/schedule/new` | dock 0; row ar--dock:3; ctx | dock 0; row ar--dock:3; ctx | dock 0; row ar--foot:3; ctx |
| `/admin/settings` | dock 3 | dock 3 | dock 3 |
| `/admin/settings/billing/plans` | dock 0 | dock 0 | dock 0 |
| `/admin/settings/disciplines` | dock 3 | dock 3 | dock 3 |
| `/admin/settings/messenger` | dock 3 | dock 3 | dock 3 |
| `/admin/settings/studio` | dock 3 | dock 3 | dock 3 |
| `/admin/settings/telegram` | dock 3 | dock 3 | dock 3 |
| `/admin/shop/orders` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/admin/shop/orders/new` | dock 3 | dock 3 | dock 3 |
| `/admin/shop/products` | dock 3 | dock 3 | dock 3 |
| `/admin/shop/products/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/bring-flowos` | dock 0 | dock 0 | dock 0 |
| `/calendar` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/classes` | dock 0 | dock 0 | dock 0 |
| `/contacts` | dock 0 | dock 0 | dock 0 |
| `/data-deletion` | dock 0 | dock 0 | dock 0 |
| `/discover` | dock 0 | dock 0 | dock 0 |
| `/error/403` | dock 0 | dock 0 | dock 0 |
| `/error/404` | dock 0 | dock 0 | dock 0 |
| `/error/500` | dock 0 | dock 0 | dock 0 |
| `/feedback` | dock 0 | dock 0 | dock 0 |
| `/guides` | dock 0 | dock 0 | dock 0 |
| `/help` | dock 0 | dock 0 | dock 0 |
| `/me/account` | dock 3 | dock 3 | dock 3 |
| `/me/bookings` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/me/feed` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/me/feedback` | dock 0; row ar--dock+ar--one:1; ctx | dock 0; row ar--dock+ar--one:1; ctx | dock 0; row ar--foot+ar--one:1; ctx |
| `/me/history` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/me/membership` | dock 3 | dock 3 | dock 3 |
| `/me/messages` | dock 3 | dock 3 | dock 3 |
| `/me/messages/c/new` | dock 3 | dock 3 | dock 3 |
| `/me/notifications` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/me/notifications/c/new` | dock 3 | dock 3 | dock 3 |
| `/me/profile` | dock 3 | dock 3 | dock 3 |
| `/me/settings` | dock 3 | dock 3 | dock 3 |
| `/me/settings/disciplines` | dock 3 | dock 3 | dock 3 |
| `/me/settings/profile` | dock 3 | dock 3 | dock 3 |
| `/me/whats-new` | dock 3 | dock 3 | dock 3 |
| `/offer` | dock 0 | dock 0 | dock 0 |
| `/onboarding/host` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/platform` | dock 3 | dock 3 | dock 3 |
| `/platform/audit` | dock 3 | dock 3 | dock 3 |
| `/platform/conversion-leads` | dock 3 | dock 3 | dock 3 |
| `/platform/feedback` | dock 3 | dock 3 | dock 3 |
| `/platform/integrations` | dock 3 | dock 3 | dock 3 |
| `/platform/legal` | dock 3 | dock 3 | dock 3 |
| `/platform/metrics` | dock 3 | dock 3 | dock 3 |
| `/platform/notifications` | dock 3 | dock 3 | dock 3 |
| `/platform/outbox` | dock 3 | dock 3 | dock 3 |
| `/platform/practitioners` | dock 3 | dock 3 | dock 3 |
| `/platform/privacy-requests` | dock 3 | dock 3 | dock 3 |
| `/platform/roles` | dock 3 | dock 3 | dock 3 |
| `/platform/studios` | dock 3 | dock 3 | dock 3 |
| `/platform/subscriptions` | dock 3 | dock 3 | dock 3 |
| `/platform/users` | dock 3 | dock 3 | dock 3 |
| `/practitioner/calendar` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/practitioner/collaborations` | dock 3 | dock 3 | dock 3 |
| `/practitioner/collaborations/new` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/practitioner/content` | dock 3 | dock 3 | dock 3 |
| `/practitioner/content/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/practitioner/events/new` | dock 0 | dock 0 | dock 0 |
| `/practitioner/find-hall` | dock 0 | dock 0 | dock 0 |
| `/practitioner/find-space` | dock 0 | dock 0 | dock 0 |
| `/practitioner/host-leases` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/practitioner/host-leases/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/practitioner/instructors` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/practitioner/instructors/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/practitioner/learning-paths/new` | dock 0 | dock 0 | dock 0 |
| `/practitioner/media-library` | dock 0 | dock 0 | dock 0 |
| `/practitioner/overview` | dock 0 | dock 0 | dock 0 |
| `/practitioner/payments` | dock 0 | dock 0 | dock 0 |
| `/practitioner/profile` | dock 3 | dock 3 | dock 3 |
| `/practitioner/profile/edit` | dock 0 | dock 0 | dock 0 |
| `/practitioner/rent-charges` | dock 3 | dock 3 | dock 3 |
| `/practitioners` | dock 0 | dock 0 | dock 0 |
| `/practitioner/schedule` | dock 0 | dock 0 | dock 0 |
| `/practitioner/settings` | dock 3 | dock 3 | dock 3 |
| `/practitioner/settings/disciplines` | dock 0 | dock 0 | dock 0 |
| `/practitioner/spaces` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/practitioner/spaces/new` | dock 0 | dock 0 | dock 0 |
| `/practitioner/spaces/new-hall` | dock 0 | dock 0 | dock 0 |
| `/practitioner/students` | dock 0 | dock 0 | dock 0 |
| `/practitioner/students/invite` | dock 0 | dock 0 | dock 0 |
| `/practitioner/trust` | dock 0 | dock 0 | dock 0 |
| `/practitioner/venues` | dock 4(four) | dock 4(four) | dock 3(four) |
| `/practitioner/venues/new` | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--dock+ar--two:2; ctx | dock 0; row ar--foot+ar--two:2; ctx |
| `/pricing` | dock 0 | dock 0 | dock 0 |
| `/privacy` | dock 0 | dock 0 | dock 0 |
| `/refund-policy` | dock 0 | dock 0 | dock 0 |
| `/settings` | dock 3 | dock 3 | dock 3 |
| `/terms` | dock 0 | dock 0 | dock 0 |
