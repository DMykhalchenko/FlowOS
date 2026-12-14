# Public API v1

Trace ID: TRC-DEVPLAT-BLUEPRINT-001

The contract a third-party app reads. The protocol (credentials, consent, tokens, rate limits) is [ADR-0028](../adr/0028-public-api-and-install-consent-protocol.md); this file is the resources.

Every request carries `Authorization: Bearer <access token>`. The token names one studio; no request takes a studio id.

| Request | Scope | Answers |
|---|---|---|
| `GET /api/v1/installation` | any | `installation_id`, `studio_id`, `scopes` |
| `GET /api/v1/classes?from=&to=` | `Scheduling.Read` | `classes[]`: `id`, `title`, `discipline`, `starts_at`, `ends_at`, `status`, `capacity`, `hall` (`id`, `name`), `instructor` (`id`, `name`) |
| `GET /api/v1/classes/{id}/bookings` | `Booking.Read` | `bookings[]`: `id`, `status`, `attendance_mode`, `requested_at`, `confirmed_at`, `cancelled_at`, `client_id` |

- `from` and `to` are instants (no offset means UTC), by the class start, at most 93 days apart.
- A draft class and a class a teacher holds in the studio's hall are not listed and answer `404`.
- No name or contact of a student is in any answer. `client_id` is the studio's own client id, and is empty for a person who booked without being its client.
- `status` of a class: `booking_open`, `paused`, `cancelled`, `alarm`, `moved_pending`.
- Errors are `{ "error": … }`: `401 invalid_token`, `403 insufficient_scope`, `429 rate_limited` (with `Retry-After`), `400 invalid_request`, `404 not_found`.

The other scopes (`Membership.Read`, `Attendance.Read`, `Client.*`, `Shop.Read`, `Leasing.Read`) and the waiting list have no read resource yet.
