# Notifications — module audit (issue #8612)

Trace ID: AUD-NOTI

Cloud audit per `docs/process/cloud-audit-template.md`, MODULE=Notifications, ISSUE=8612. Read-only through this report: no production code changed. Every finding cites `path:line` as read on `main` @ `eb74c5d`. Priorities are proposals; the maintainer decides.

## Summary

| | Count |
|---|---|
| S1 — breaks an invariant / tenancy / boundary | **1** (AUD-NOTI-003, reclassified by the maintainer at STOP 1) |
| S2 — real debt with a concrete cost | **6** (001, 002, 004, 005, 006, 007) |
| S3 — cosmetic / documentation / defence in depth | **13** (008 … 020) |
| Reproduced by an expected-failing test | **3** (001, 002, 003) — branch `fix/notifications-repro-tests-8612` |
| Unverified (no reproducible unit-level path; reason given per finding) | 4 S2 + most S3 |

Revision history: first pass 0 S1 / 7 S2 / 11 S3 (commit `4dcf3f0`). After STOP 1 (2026-10-26): AUD-NOTI-003 → S1/P1; the workers and policies read in full for the template categories added AUD-NOTI-019 and 020; statuses added (below).

Money-module category (6) does not apply: Notifications holds no amounts.

Headline: the aggregates are tenant-marked and the module boundary is clean. The cost is concentrated in three places — (1) rules the aggregate states but no production caller can trigger (002) or a terminal state it lets you leave (001), (2) an unvalidated URL the server later calls (003), and (3) **personal data policy for this module is written down (`docs/architecture/data-retention.md:245-246`) but not built**, with the plan itself colliding with two unique indexes (004–007).

## Baseline

See *Baseline and reproduction results* at the end of this file (filled in after the cloud build).

## Finding status board (after STOP 1)

| Finding | Sev | Status | Issue | Next |
|---|---|---|---|---|
| 001 `Undeliverable` resurrected | S2 | **reproduced** (1 failing) | I1 | fix, then drop `KnownDefect` trait |
| 002 mandatory guard unreachable | S2 | **reproduced** (2 failing) | I2 | fix in handlers; aggregate guard gets its own Stage 4 test |
| 003 push endpoint SSRF | **S1** | **reproduced** — registration (8 rows) and sender path (5 rows); egress filtering **unconfirmed** | I3 | fix per issue; `/security-review` |
| 004 no erasure path | S2 | unverified | I4 | **blocked** on the owner ruling (shared with Payments) |
| 005 sentinel vs unique indexes | S2 | unverified (reasoning from index definitions) | I4 | **blocked** (same ruling) |
| 006 merge leaves person-keyed rows | S2 | **decision needed** — not assumed either way | I5 | maintainer: are `NotificationRequest`, `PushSubscription`, `ActionItem` intentionally outside DEC-137 merge? |
| 007 third-party data in `Parameters`, no retention | S2 | unverified | I4 | **blocked** (same ruling) |
| 008 14 unregistered keys | S3 | confirmed by search | I6 | — |
| 009 / 010 / 015 docs vs enforced | S3 | confirmed | I7 | — |
| 011 ActionItem parity | S3 | ambiguous | I9 | decision first |
| 012 / 013 / 020 concurrency, idempotency | S3 | unverified (needs PostgreSQL) — 020 is a latent coupling, read in code | I8 | reproduce on PostgreSQL first |
| 014 boundary report | S3 | report only | — | — |
| 016 unconsumed handlers | S3 | planned consumer | — | — |
| 017 enforced-untested rows | S3 | **closed** on `task/notifications-test-gaps-8612` (`b51ccb7`): 37 tests, 21/21 mutations caught | — | exclusions listed in *Stage 4 results* |
| 018 aggregate/handler validation split | S3 | report only | — | — |
| 019 unmapped sender exceptions | S3 | read in code, not reproduced | I10 | — |

## Stage 0–1 — Traceability matrix

Sources read: `docs/domain/invariants.md:906-920` (only two Notifications invariants are documented), `docs/domain/aggregates.md:409-437`, `docs/architecture/notification-architecture.md`, `docs/architecture/data-retention.md` (§ notification rows, 135-170, 215-256), `docs/domain/decision-log.md` DEC-137 table, `docs/architecture/domain-event-outbox.md:140-175`, `docs/ui/pages/me/notifications/spec.md:123`.

Status: covered · enforced-untested · not-enforced · undocumented-enforced · ambiguous. "Domain test" means `tests/Unit/FlowOS.Tests.Unit.Notifications.Domain`; "App test" `…Application`; "Integration" `tests/Integration/FlowOS.Tests.Integration.Notifications.Domain` (not run in this audit).

| # | Invariant (doc ref) | Enforced where | Error key | Test(s) | Status |
|---|---|---|---|---|---|
| 1a | INV-NTF-001 duplicate delivery prevented (`invariants.md:908-913`) — handler + DB | `Application/Commands/RequestNotificationCommand.cs:93-124`; fast path `Infrastructure/Persistence/NotificationRepository.cs:72`; indexes `NotificationsDbContext.cs:150` (pending, `status = 1`) and `:180` (in-app, no status filter) | `notification.duplicate_request` | App `NotificationsHandlerTests.cs:837-847, 889`; Integration `ClassTermsChangedDedupTests`, `NotificationRequestStudioLessHandlerTests` | covered — but see 1c |
| 1b | same, aggregate gate | `Domain/Entities/NotificationRequest.cs:137-138` (caller-supplied `duplicateRequest` bool) | `notification.duplicate_request` | none in Domain project | enforced-untested (AUD-NOTI-017) |
| 1c | INV-NTF-001 wording "must be prevented" vs the accepted at-least-once duplicate | `NotificationRepository.cs:72-100` (only `Requested` rows, in-app and one-shot templates block a repeat) | — | App `NotificationsHandlerTests.cs:853-870` asserts the repeat is **not** blocked | ambiguous (AUD-NOTI-010) |
| 2a | INV-NTF-002 valid configured channel (`invariants.md:915-920`) | `RequestNotificationCommand.cs:144-185` (computes *recipient/tenant preference*, not channel configuration) → `NotificationRequest.cs:134-135` | `notification.channel_not_configured` | Domain `Create_WhenChannelMissing_ThrowsStableErrorCode`; App handler tests | ambiguous (AUD-NOTI-009) |
| 2b | INV-NTF-002 valid template | none — unknown key falls back to Operational/Normal by design (`Domain/Taxonomy/NotificationTaxonomy.cs:13, 242-243`); `notification.template_not_found` (`commands-and-queries.md:366, 1082`) exists nowhere in code | `notification.template_not_found` (phantom) | — | not-enforced (by design) (AUD-NOTI-009) |
| 3 | A request with no studio is addressed to an `actor:` (DEC-366, `aggregates.md:413`) | `NotificationRequest.cs:131-132`; `RequestNotificationCommand.cs:80-81` | `notification.studio_less_requires_actor_recipient` | Domain `NotificationRequestStudioLessTests`; Integration | covered |
| 4 | A recipient ref must name somebody | `RequestNotificationCommand.cs:76-77` (handler only; the aggregate accepts any string on the tenant path) | `notification.invalid_recipient_ref` | App `NotificationsHandlerTests.cs:826-834` | covered (handler); aggregate gap AUD-NOTI-018 |
| 5 | `TenantId` view throws for a studio-less request | `NotificationRequest.cs:25-26` | `notification.tenant_id_not_applicable_for_studioless_request` | Integration `NotificationRequestStudioLessTests` only | enforced-untested at unit level (AUD-NOTI-017) |
| 6 | A `Sent` row never regresses | `NotificationRequest.cs:176, 201, 231` | — (returns `false`) | Domain `MarkUndeliverable_OnAnAlreadySentRow_Refuses` only; `MarkSent`/`MarkFailed` on a Sent row untested | enforced-untested (AUD-NOTI-017) |
| 7 | Attempt-key idempotency | `NotificationRequest.cs:14, 175, 200, 230` (in-memory set, not persisted — `NotificationsDbContext.cs:94-136` maps no column for it) | — | Domain `MarkFailed_WithSameAttemptKey_IsIdempotent`, `MarkUndeliverable_WithSameAttemptKey_IsIdempotent`; `MarkSent` same-key untested | covered within one instance; across loads see AUD-NOTI-013 |
| 8 | **`Undeliverable` is terminal** ("nothing WILL ever retry it", `NotificationDeliveryStatus.cs`, #6412) | **not enforced**: `MarkFailed`/`MarkSent` only refuse `Sent` (`NotificationRequest.cs:201, 176`) | — | reproduction (AUD-NOTI-001) | **not-enforced** |
| 9 | In-app is `Sent` at creation (#3679) | `NotificationRequest.cs:161-165` | — | Domain `ANewInAppRequest_IsAlreadyDelivered` | covered |
| 10 | A captured recipient address is forgotten once delivery is over (`data-retention.md:148`) | `NotificationRequest.cs:189, 215, 240, 256` | — | Domain 5 tests (`…ForgetsTheCapturedAddress`, `…KeepsTheCapturedAddress`) | covered |
| 11a | A mandatory preference cannot be disabled — tenant aggregate | `Domain/Aggregates/NotificationPreference.cs:55, 69` | `notification.preference_update_denied` | Domain `NotificationPreferenceTests` (2) | covered at aggregate; **unreachable in production** (11c) |
| 11b | same — platform aggregate | `Domain/Aggregates/PlatformNotificationPreference.cs:70, 84` | `notification.preference_update_denied` | none in Domain project | enforced-untested (AUD-NOTI-017) |
| 11c | the flag is supplied by callers | all three production callers pass `IsMandatory: false`: `Web/Notifications/NotificationsAdminClient.cs:432, 543`, `NotificationEndpoints.cs:118` | — | reproduction (AUD-NOTI-002) | **not-enforced** |
| 12 | Tenant defaults: Transactional always on, Marketing never default-on (DEC #2859) | `Domain/Aggregates/TenantNotificationDefaults.cs` `IsEnabledByDefault` | — | Domain `TenantNotificationDefaultsTests` (11) | covered |
| 13 | Quiet-hours window valid (tz, non-empty) | `Domain/ValueObjects/QuietHoursWindow.cs:23-26` | `notification.quiet_hours_invalid_timezone`, `notification.quiet_hours_empty_window` | Domain `QuietHoursTests` | covered (value object); `PlatformQuietHours.Create/Set` aggregate has no Domain test (AUD-NOTI-017) |
| 14 | Critical bypasses quiet hours; digest eligibility | `Domain/Taxonomy/QuietHoursPolicy.cs`, `DigestPolicy.cs` | — | Domain `QuietHoursTests`, `DigestPolicyTests` | covered |
| 15 | ActionItem: recipient/subject required, deadline ≥ visible, space recipient = its tenant | `Domain/ActionItems/ActionItem.cs:69-78` | `action_item.recipient_required`, `…subject_required`, `…deadline_before_visible`, `…space_recipient_tenant_mismatch` | Domain `ActionItemTests` (22) | covered |
| 16 | ActionItem closed never reopens; unique per (tenant, recipient, type, subject), NULLS NOT DISTINCT | `ActionItem.cs:91-127`; `NotificationsDbContext.cs:60-66` | — | Domain `ActionItemTests`; Integration `ActionItemUniquenessTests` | covered |
| 17 | `client:` recipient with no studio is refused (DEC-366 analogue for ActionItem) | none — `ActionItem.Create` checks only the `space:` case (`ActionItem.cs:71`) | — | — | ambiguous (AUD-NOTI-011) |
| 18 | PushSubscription: one row per endpoint | `NotificationsDbContext.cs:253`; `Application/Commands/SubscribePushCommand.cs:26-47` | — | App `SubscribePushHandlerTests` (fake repository) | covered; concurrent-registration violation unhandled (AUD-NOTI-012) |
| 19 | PushSubscription field lengths / actor required | `Domain/Aggregates/PushSubscription.cs:49, 73` | `push_subscription.field_too_long`, `push_subscription.actor_required` | Domain `Register_RefusesAnOverlongEndpoint` (asserts the exception type, not the key); `actor_required` untested | enforced-untested (AUD-NOTI-017) |
| 20 | PushSubscription endpoint is a legitimate push-service URL | **none** (`PushSubscription.cs:67-84` checks length only; `PushEndpoints.cs:30-48` checks blank only) | — | reproduction (AUD-NOTI-003) | **not-enforced** |
| 21 | Delivery gate: own preference wins → tenant default → platform floor; Transactional bypasses both | `RequestNotificationCommand.cs:144-185` | `notification.channel_not_configured` | App `NotificationsHandlerTests` (46 facts) | covered |
| 22 | Retry ceiling honours the dispatcher's `WillRetry` verdict (#3862) | `NotificationRepository.cs:35-58`; `DigestDeliveryQuery.cs:25-38` | — | Integration `NotificationRepositoryGetDueForDeliveryTests`, `DigestDeliveryQueryGetDueTests` | covered |
| 23 | Account merge drops the retired actor's preferences (DEC-137 §4) | `Application/Commands/DropNotificationPreferencesOnMergeHandler.cs` | — | App `DropNotificationPreferencesOnMergeHandlerTests` (5) | covered for the four preference shapes; the other person-keyed rows are `MoveNotificationRecordsOnMergeHandler` (AUD-NOTI-006, resolved by DEC-388, #8686) |
| 24 | Account deletion erases/anonymises Notifications data (`data-retention.md:245-246`) | `Web/Notifications/NotificationsAccountErasureHandler.cs` → `ErasePersonNotificationsHandler` (#8685, 2/3) | — | Unit `NotificationRequestAnonymiseTests`, `ErasePersonNotificationsHandlerTests`; Integration `ErasePersonNotificationsHandlerTests` (PostgreSQL) | **enforced** (AUD-NOTI-004/005, ruled in `data-retention.md` → Notifications ruling) |
| 25 | Notification-log retention 6–12 months (`data-retention.md:21`) | `Web/Notifications/NotificationRetentionWorker.cs` → `PurgeExpiredNotificationsHandler` (#8685, 3/3), 12 months | — | Unit `NotificationRetentionAndSubjectScrubTests`; Integration (PostgreSQL) | **enforced** for `notification_requests`; rows about an erased client are scrubbed by `NotificationsClientErasureHandler` where the row carries `SubjectClientId` (AUD-NOTI-007) |
| 26 | Tenancy marker on every aggregate | `NotificationRequest`, `ActionItem` → `INullableTenantOwned`; `NotificationPreference`, `TenantNotificationDefaults` → `ITenantOwned`; `PlatformNotificationPreference`, `PlatformQuietHours`, `PlatformDigestPreference`, `PushSubscription` → `IPlatformOwned` (read in the 8 aggregate files) | — | architecture tests (not run here) | covered. No child entities exist. |

`undocumented-enforced`: rows 3–10, 13–19 are enforced and tested but absent from `docs/domain/invariants.md`, which lists only INV-NTF-001/002 (AUD-NOTI-015).

## Stage 2 — Findings

Each finding: severity · category (template §Stage 2) · evidence · consequence · proposed action · reproduction status. "Unverified" is stated where no failing test could be written without inventing an API.

### S2

**AUD-NOTI-001 · S2 · cat. 3 — `Undeliverable` is not terminal; `MarkFailed` resurrects it.**
- Evidence: `NotificationRequest.cs:195-204` (`MarkFailed` guards only `Status == Sent`), `:170-177` (`MarkSent` likewise), `:225-243`. The enum comment says nothing "WILL ever retry it, and nothing COULD" (`NotificationDeliveryStatus.cs`, #6412).
- Consequence: a later `MarkFailed(willRetry: true)` on an `Undeliverable` row sets `Failed`, `WillRetry = true`, `RetryCount += 1` and raises `NotificationFailed` after `NotificationUndeliverable` was already published. `GetDueForDeliveryAsync` (`NotificationRepository.cs:35-58`) then re-polls it (`Failed && WillRetry && RetryCount < max`) — a recipient with no address is retried, and the separation #6412 introduced (an expected no-address outcome must not count as a delivery failure) is lost.
- Reachability: needs a second attempt to reach a row another attempt already finalised (two dispatchers racing). Deployment is a single `web` container, so this is improbable today — hence the aggregate, not the worker, is the right place for the fix.
- Action: `MarkFailed` and `MarkSent` return `false` for an `Undeliverable` row, the way `MarkUndeliverable` already does for a `Sent` one (`NotificationRequest.cs:231`); add the domain tests. Whether `MarkSent` should be allowed to leave `Undeliverable` is the maintainer's call — the reproduction covers `MarkFailed` only.
- Reproduction: **yes** — `NotificationRequestAuditReproTests.MarkFailed_OnAnUndeliverableRow_IsRefused_AndTheRowStaysUndeliverable`.

**AUD-NOTI-002 · S2 · cat. 3 — the "mandatory preference cannot be disabled" guard is unreachable in production.**
- Evidence: aggregates take `isMandatory` from the caller (`NotificationPreference.cs:55, 69`; `PlatformNotificationPreference.cs:70, 84`); the handlers forward the command flag (`SetNotificationPreferenceCommand.cs:33, 39`); **every** production caller hard-codes `IsMandatory: false` (`NotificationsAdminClient.cs:432, 543`; `NotificationEndpoints.cs:118`). The delivery side's comment relies on the aggregate guard ("mandatory preferences already can't be disabled via … `isMandatory` guard", `RequestNotificationCommand.cs:133-134`), but the real, taxonomy-derived rule (`IsOptOutable`) is applied only at delivery (`:153`) and hidden in the UI (`NotificationsSettingsBody.razor:332`).
- Consequence: `PUT` on the preferences endpoint (`NotificationEndpoints.cs:106-119`) stores an opt-out for a Transactional type (e.g. `booking.confirmed`) and answers 200. Delivery is unaffected (bypass at `:153`), but every read now says the person disabled a receipt they cannot disable.
- Action: derive `isMandatory` inside the handlers from `NotificationTaxonomy.Classify(type).IsOptOutable`; drop the caller flag (or keep it only as an additional restriction).
- Reproduction: **yes** — `NotificationPreferenceMandatoryAuditReproTests` (tenant and platform variants).

**AUD-NOTI-003 · S1 (maintainer ruling at STOP 1; audited as S2) · P1 · cat. 3/4 — Web Push endpoint is a user-supplied URL the server later calls (SSRF).**
- Evidence: `PushEndpoints.cs:30-48` accepts any non-blank `Endpoint`; `PushSubscription.cs:67-84` validates length only; `SubscribePushCommand.cs:41` stores it; `VapidWebPushSender.cs:26-33` builds `new global::WebPush.PushSubscription(target.Endpoint, …)` and sends; `WebPushChannelServiceCollectionExtensions.cs:16` registers a plain singleton `WebPushClient`. No scheme, host or address check exists in the module or the endpoint (searched `https`, `Uri`, `Scheme`, `host` under `Infrastructure/WebPush`).
- **Library behaviour now measured, not assumed:** with a recording `HttpClient`, `web-push-csharp` 1.0.13 passes `https://169.254.169.254/…`, `https://127.0.0.1:8080/…`, `https://[::1]/…`, `https://10.0.0.5/…` and a cleartext `http://…` URL straight to the HTTP layer (5 of 5 issued a request; see *Baseline and reproduction results*).
- Consequence: any signed-in person can register such a URL, then cause one of their own notifications to dispatch. The server POSTs an encrypted body with a signed VAPID `Authorization` header to it. The response is not returned, but the outcome is observable: 404/410 deletes the row (`VapidWebPushSender.cs:41-45`), anything else retries — a blind probe of the internal network. A public host name that later resolves to a private address (DNS rebinding) passes any check done only at registration.
- **Unconfirmed: whether production egress filtering exists** (outside the repository). The finding stands without it — the application must not depend on the network to refuse what it should refuse — but the realised impact depends on it.
- Action (maintainer's specification): (1) https only; (2) reject loopback, link-local, private and reserved ranges, for IP literals and `localhost`-style names, in `PushSubscription.Register`/`Refresh` (`push_subscription.endpoint_invalid`, key to be registered — I6); (3) **re-validate the resolved IP at send time**, not only at registration — in infrastructure, with a `SocketsHttpHandler.ConnectCallback` that resolves the host, rejects non-public addresses and connects to the validated IP; (4) keep an allow-list of known push-service hosts as defence in depth if the maintainer wants it. Run `/security-review`.
- Reproduction: **yes, two levels.** Registration: `PushSubscriptionEndpointAuditReproTests` (8 rows + 3 controls). Sender path: `VapidWebPushSenderEndpointAuditReproTests` (5 rows + 2 controls; commit `973e807`). **Not reproducible at unit level:** the DNS-rebinding case (a public name resolving to a private address) needs a resolver seam the sender lacks; sketched in issue I3.

**AUD-NOTI-004 · S2 · cat. 1 — Notifications data has no erasure path (policy written, nothing built).**
- Evidence: `data-retention.md:245-246` prescribes anonymise (`NotificationRequest`) and erase (four preference shapes). The ruling itself says it "does not authorise any erasure code until the owner approves it" (`:215`). Siblings already consume `PrivacyRequestCompleted` for `AccountDeletion` (`Web/Conversations/ConversationsAccountErasureHandler.cs:21`, `Booking/BookingStudentNoteErasureHandlers.cs`, `Relationships/CollaborationRecommendationErasureHandler.cs`, registered `Program.cs:976-1013`); nothing in `Modules/Notifications` or `Web/Notifications` does. `PushSubscription` and `ActionItem` are not in the retention table at all (`:229-248`).
- Consequence: after an account deletion completes, the person's push subscriptions (device endpoint + keys), preferences, quiet hours, digest cadence, action items and notification history remain.
- Action: implement the consumer once the owner approves the sentinel design; add `PushSubscription` (erase) and `ActionItem` (anonymise/erase) to the table first.
- Reproduction: no — there is no code to fail. **Unverified** at runtime.

**AUD-NOTI-005 · S2 · cat. 1 — the planned anonymise-in-place would collide with unique indexes.**
- Evidence: the plan replaces `RecipientRef` with one shared sentinel (`data-retention.md:245`). `ux_notification_requests_inapp_correlation` is unique on `(tenant, recipient_ref, correlation_key, template_key)` for `channel = InApp` **with no status filter** (`NotificationsDbContext.cs:174-180`); `ux_notification_requests_pending_correlation` covers `Requested` rows (`:150`); `ux_action_items_recipient_type_subject` is unique on `(tenant, recipient_ref, type, subject_kind, subject_id)` (`:60-66`).
- Consequence: any fan-out that shares a correlation key and template across recipients (e.g. `ReleaseNotePublishedNotificationHandler`, whose in-app uniqueness key is the window id — `ReleaseNotePublishedNotificationHandler.cs:27`) produces identical keys once two recipients map to the same sentinel; the second erase fails with a unique violation, partway through a deletion. Same hazard for action items.
- Action: decide before building: a per-person tombstone (the alternative named at `data-retention.md:227`), or delete in-app / pending rows rather than rewrite them.
- Reproduction: no (needs PostgreSQL and the not-yet-existing erase code). **Unverified**; reasoning from the index definitions only.

**AUD-NOTI-006 · S2 · ambiguous — an account merge drops preferences but leaves three other person-keyed record types.**
- Evidence: DEC-137's table lists only "notification preferences — retired account's are dropped" (`decision-log.md` DEC-137 §4); `DropNotificationPreferencesOnMergeHandler.cs` removes the four preference shapes and nothing else. `NotificationRequest.RecipientRef = actor:<retired>`, `PushSubscription.ActorId`, `ActionItem.RecipientRef = actor:<retired>` are untouched. `PushSubscription` (DEC-264, #7454) and `ActionItem` (DEC-361) postdate DEC-137.
- Consequence: the survivor loses the retired account's inbox history and open action items (read by the survivor's refs, `ActionItemReader`); the retired (kept, disabled) account keeps live device subscriptions.
- Status: DEC-137 is silent rather than contrary, so this is a gap to decide (move, drop, or leave), not a proven defect. **Resolved (#8686, DEC-388):** `ActionItem` moves to the survivor, `PushSubscription` is dropped, `NotificationRequest` is left on purpose; `MoveNotificationRecordsOnMergeHandler` carries the first two.
- Reproduction: no — would require inventing the handler contract. **Unverified.**

**AUD-NOTI-007 · S2 · cat. 1 — third-party personal data sits in `notification_requests.parameters`; no retention sweep.**
- Evidence: handlers write a client's name and free-text notes into the row — `BookingHostNotifiedNotificationHandler.cs:176` (`Name` = client first/last, addressed to the host), `PaymentHostNotificationHandler.cs:191, 199`, `PaymentRefundOwedHostAlertHandler.cs:150, 158`, `SessionInterestRequestedNotificationHandler.cs:127, 130` (`Name`, `Note`), `CollaborationRecommendedNotificationHandler.cs:151, 157`. The column is plain `jsonb` (`NotificationsDbContext.cs:120`). The only thing the aggregate ever scrubs is `RecipientAddress` (`NotificationRequest.cs:256-271`). `data-retention.md:245` states the row "holds no raw contact info once delivery is over … only the pointer re-identifies" — a name is not an address, but it re-identifies. No code deletes a `notification_requests` row (grep for `Remove`/`ExecuteDelete` in the module and `Web/Notifications`: none), against "Notification logs: 6-12 months" (`data-retention.md:21`).
- Consequence: when a *client* is erased in CRM, rows addressed to the host (data subject ≠ recipient) keep the client's name; and the table grows without bound.
- Action: extend the retention ruling to name `Parameters`; a retention sweep and an erase keyed by data subject, not only by recipient.
- Reproduction: no. **Unverified** at runtime (code-reading only).

### S3

**AUD-NOTI-008 · S3 · cat. 2 — 14 error keys thrown by this module are unknown to the shared-kernel error registry.**
Keys: `notification.preference_update_denied`, `notification.quiet_hours_empty_window`, `notification.quiet_hours_invalid_timezone`, `notification.tenant_id_not_applicable_for_studioless_request`, `notification.email_mailbox_rejected`, `notification.email_address_invalid`, `notification.email_plaintext_required`, `notification.email_reply_to_invalid`, `action_item.recipient_required`, `action_item.subject_required`, `action_item.deadline_before_visible`, `action_item.space_recipient_tenant_mismatch`, `push_subscription.actor_required`, `push_subscription.field_too_long` (zero hits under `src/BuildingBlocks`). `DomainErrorLocalizer.Localize` returns `"Error: <code>"` for them (`DomainErrorLocalizer.cs:759-765`) and `HttpStatusFor` falls to 422. Mitigation exists in the Web client (`TryLocalize`, #2708), so a person sees a generic line, never the code. The Architecture localizer test references `DomainErrorCodes` constants (`tests/Architecture/FlowOS.Tests.Architecture/Errors/DomainErrorLocalizerTests.cs:172, 218`; read in part only), so a literal thrown from a domain type is not something it can be seen to cover. Action: register them (constants + uk/en text) and add a guard test that every thrown key resolves.

**AUD-NOTI-009 · S3 · cat. 2/5 — `notification.channel_not_configured` means "the recipient or studio opted out", and INV-NTF-002's template half does not exist.**
`IsChannelConfiguredAsync` (`RequestNotificationCommand.cs:144-185`) answers "does this person/studio allow it"; no code checks channel configuration. Of ~30 callers only two name the code (`NotificationsAdminClient.cs:328`, `ParticipantReminderSweeper.cs:227`); the rest fall into a generic "domain refused … Not retried" warning, so a normal opt-out is logged as a refusal. `notification.template_not_found` is documented (`commands-and-queries.md:366, 1082`) and thrown nowhere. Action: rename or split the key; correct INV-NTF-002 to what is enforced.

**AUD-NOTI-010 · S3 · cat. 5 — INV-NTF-001 says duplicates "must be prevented"; the accepted behaviour is "a duplicate email, never a lost alert".**
`domain-event-outbox.md:158-164` records the accepted cost; the dedup is deliberately limited to `Requested` rows, in-app and registered one-shot templates (`NotificationRepository.cs:72-100`), and a test pins the repeat as allowed (`NotificationsHandlerTests.cs:853-870`). Action: reword the invariant; not a code defect.

**AUD-NOTI-011 · S3 · cat. 3 — ActionItem does not mirror two NotificationRequest guards.**
(a) DEC-366 refuses `client:` with no studio on `NotificationRequest` (`NotificationRequest.cs:131-132`); `ActionItem.Create` accepts it (`ActionItem.cs:71` checks only `space:`). The docs do not state the rule for ActionItem, so this is ambiguous, not a violation. (b) `ResolveActionItemsHandler` → `GetOpenBySubjectAsync` (`ResolveActionItemsCommand.cs:27`, `ActionItemRepository.cs:71-77`) matches on type/kind/subject id with no tenant; subject ids are GUIDs and callers are internal events, so no cross-tenant path was found, but the tenant is not part of the contract.

**AUD-NOTI-012 · S3 · cat. 2 — a concurrent push registration of the same endpoint surfaces as an unhandled unique violation.**
`SubscribePushHandler` is check-then-insert (`SubscribePushCommand.cs:26-47`) against `ix_push_subscriptions_endpoint` (`NotificationsDbContext.cs:253`) with no `DbUpdateException` handling, unlike `NotificationRepository.TryAddAsync` and `ActionItemRepository.TryAddAsync`. Two tabs posting the same endpoint at once leave the loser with a 500 (`DomainProblemDetailsMiddleware` treats only dot-keyed `InvalidOperationException`). Also unverified: that EF orders the delete-then-insert of the same endpoint (the "device changed owner" branch, `:39-41`) safely in one `SaveChanges`. Not reproducible at unit level.

**AUD-NOTI-013 · S3 · cat. 3 — attempt-key idempotency lives in an unpersisted set; the row has no concurrency token.**
`_processedAttemptKeys` (`NotificationRequest.cs:14`) is a private field EF does not map, so it is empty on every load; the README's "retry-safe attempt processing with idempotent attempt keys" holds only within one in-memory instance. In practice the keys differ per attempt (`{Id}:{RetryCount + 1}`, e.g. `TelegramNotificationDispatchWorker.cs:103`) and a single dispatcher serialises them, so two concurrent loads would be needed to produce a duplicate `NotificationSent`/`NotificationFailed`. Unverified (needs two contexts on PostgreSQL).

**AUD-NOTI-014 · S3 · cat. 4 — boundary report.**
Module ↔ module: **clean** — Notifications' `.csproj` files reference only its own layers and `BuildingBlocks`; no `using FlowOS.Modules.<other>` in the module; no other module references it (`grep` over `src/Modules`). Web: `NotificationsDbContext` is named only in `Program.cs` and `MigrationHistoryBackfill.cs` (composition root / startup). Web → Application is by design. Web → **Infrastructure types outside `Program.cs`**: `Notifications/Letter/EmailLetterComposer.cs:5`, `Notifications/Letter/EmailLetterReplyTo.cs:3`, `Notifications/EmailNotificationDispatchWorker.cs:12` (`…Infrastructure.Email`), `Notifications/PushEndpoints.cs:5` (`…Infrastructure.WebPush.WebPushOptions`). Options/sender types, not persistence; report for the maintainer to accept or move.

**AUD-NOTI-015 · S3 · cat. 5 — documentation drift.**
- `docs/domain/events.md` documents 3 of the module's 12 events (`NotificationRequested/Sent/Failed`, `:951-969`); the other nine — `NotificationUndeliverable`, `ActionItemChanged`, `PushSubscriptionRegistered`, `NotificationPreferenceUpdated`, `PlatformNotificationPreferenceUpdated`, `PlatformQuietHoursUpdated`, `PlatformDigestPreferenceUpdated`, `TenantNotificationDefaultsUpdated`, `TenantDefaultQuietHoursUpdated` — are absent (0 hits each; control `NotificationSent` = 1).
- `commands-and-queries.md:354-362` and `traceability-matrix.md:110` list `PrepareNotification`, `RetryNotification`, `GetNotificationById`, `GetFailedNotifications` — none exist (the failed-notifications reader is `ListFailedNotificationsForOperatorQuery`); the lifecycle `Requested → Prepared → Sent/Failed` (`:1080`) omits `Undeliverable` and has no `Prepared`.
- `notification-architecture.md:14` and decision-log D14-H7 call `ActionItem` "tenant-owned"/`ITenantOwned`; the code and DEC-361 make it `INullableTenantOwned`.
- `src/Modules/Notifications/README.md` still describes the #26 baseline.
- `invariants.md:906-920` documents two invariants for a module enforcing ~20 rules (matrix rows 3–19).
- `data-retention.md:229-248` omits `PushSubscription`, `ActionItem`, `TenantNotificationDefaults`.

**AUD-NOTI-016 · S3 · cat. 5 — unconsumed code.**
`GetClosedActionsQueryHandler` and `GetOpenActionCountQueryHandler` are registered (`NotificationsInfrastructureExtensions.cs:36-37`) and referenced only by tests; the Web reads open items through `GetOpenActionsQueryHandler`. Not dead: the closed-item informational rows are an announced, unbuilt consumer (`docs/ui/pages/me/notifications/spec.md:123`, D14-I2). `…AssemblyMarker` classes have zero references but are the same convention in other modules. No commented-out code found in the module (pattern search, zero hits).

**AUD-NOTI-017 · S3 · cat. 5 — enforced-untested rows (the Stage 4 list).**
Matrix rows 1b, 5, 6 (`MarkSent`/`MarkFailed` on a `Sent` row; `MarkSent` same-key), 11b, 13 (`PlatformQuietHours`, `PlatformDigestPreference` aggregates), 19, and `notification.not_found` in the three `Mark*` handlers (`MarkNotificationSentCommand.cs:25`, `…FailedCommand.cs:26`, `…UndeliverableCommand.cs:25`; no test asserts the key). Hygiene otherwise good: Domain tests are synchronous with no mocks or `Skip`; NSubstitute appears in two Application test files (permitted); no `// Arrange/Act/Assert` comments (a first scan matched `// Actor …` and was retracted).

**AUD-NOTI-018 · S3 · cat. 3 — the aggregate does not validate what only the handler validates.**
`NotificationRequest.Create` checks `recipientRef` shape only on the studio-less path (`:131`); `RequestNotificationHandler` is its only production caller (`:76-77`), so nothing is exposed today, but the domain tests create requests for `client:42` (`NotificationRequestTests.cs:16-23`). Preconditions use `ArgumentException.ThrowIfNullOrWhiteSpace` (`:122-128`) rather than dot-keyed errors — consistent with the repository, noted only against the template's wording.

**AUD-NOTI-019 · S3 · cat. 2/3 — an exception no worker maps never reaches `MarkFailed`; the failure code can be free text.**
`EmailNotificationDispatchWorker.ProcessOneAsync` maps `ok == false` and `InvalidOperationException` to marks (`EmailNotificationDispatchWorker.cs:144-173`); `WebPushNotificationDispatchWorker.ProcessOneAsync` maps only the sender's three outcomes, and `VapidWebPushSender` catches only `WebPushException` (`VapidWebPushSender.cs:41, 46`), so an `HttpRequestException`/timeout from an unreachable endpoint (exactly what an internal-address probe produces) escapes. Any other exception falls to the tick-level `catch (Exception)` that logs and continues (`EmailNotificationDispatchWorker.cs:85`, `WebPushNotificationDispatchWorker.cs:62`, `TelegramNotificationDispatchWorker.cs:74`). Since only `MarkFailed` advances `RetryCount`, such a row stays `Requested` and is re-attempted every 30 s with no ceiling — the failure #4133 already found and fixed for the digest path (`DigestDispatchWorker.cs:133-148`) for one exception type only. Also: the `InvalidOperationException` branch records `ex.Message` as `FailureCode` unvalidated (`EmailNotificationDispatchWorker.cs:164-172`; `DigestDispatchWorker.cs:147-148`), while the column holds 128 characters (`NotificationsDbContext.cs:96`, `failure_code` `HasMaxLength(128)`). Reachability depends on which exceptions the senders can throw; not reproduced. Action: a catch-all in the senders' callers that records `MarkFailed(willRetry: bounded)` with a fixed code; validate `FailureCode` against `IsDomainErrorCode`.

**AUD-NOTI-020 · S3 · cat. 3 — the digest worker's attempt key does not change between attempts; it works only because the idempotency set is not persisted.**
Per-item workers use `{Id}:{RetryCount + 1}` (e.g. `TelegramNotificationDispatchWorker.cs:103`); `DigestDispatchWorker` uses the constant `{Id}:digest` for `MarkSent`, `MarkFailed` and `MarkUndeliverable` alike (`DigestDispatchWorker.cs:157, 169, 215, 225`). Today each load starts with an empty `_processedAttemptKeys` (AUD-NOTI-013), so every digest retry is accepted. **If AUD-NOTI-013 is fixed by persisting processed keys, the second digest attempt's `MarkFailed`/`MarkSent` returns `false` (`NotificationRequest.cs:200`) and is dropped: `RetryCount` never advances and a `Failed` + `WillRetry` row is re-sent on every tick.** A precondition for I8, recorded there.

## Calibration notes

- **Files read** (whole unless noted): Domain — `NotificationRequest`, `ActionItem`, `ActionItemRecipient`, `RecipientRef`, `NotificationDeliveryStatus`, `NotificationChannel`, the six aggregates, `PushSubscription`, `QuietHoursWindow` (head), `NotificationTaxonomy` (head and `Classify`), `NotificationParameterKeys`. Application — `RequestNotification`, the three `Mark*`, `SubscribePush`, `CreateActionItem`, `ResolveActionItems`, `ExpireDueActionItems`, both `Set*Preference`, `DropNotificationPreferencesOnMerge`, `GetOpenActions`, `GetClosedActions`, `ActionItemReader`, both preference repository interfaces. Infrastructure — `NotificationsDbContext`, `NotificationRepository`, `ActionItemRepository`, `PushSubscriptionRepository`, `DigestDeliveryQuery`, `VapidWebPushSender`, `WebPushChannelServiceCollectionExtensions`. Web — `PushEndpoints`, excerpts of `NotificationEndpoints`, `NotificationsAdminClient`, `ParticipantReminderSweeper`, `BookingHostNotifiedNotificationHandler`, `ActionItemsClient`, `PlatformAccountsMergedNotificationPreferenceHandler`, `ConversationsAccountErasureHandler`; `Program.cs` by search.
- **Read after STOP 1** (for the template categories): `TelegramNotificationDispatchWorker` (lines 40-184), `EmailNotificationDispatchWorker` (30-257), `WebPushNotificationDispatchWorker` (30-151), `DigestDispatchWorker` (40-263), `MessengerNotificationDispatchWorker` (100-260), `QuietHoursPolicy`, `DigestPolicy`, `RecipientPolicyEmailSender`, `SmtpEmailSender` (40-156). Result per category — (1) anonymise/erase: nothing new beyond 004-007; (2) constraints→errors: 019; (3) guards: 019, 020; (4) boundaries: workers resolve handlers through `IServiceScopeFactory` and reach repositories only via Application interfaces — no `DbContext` use, consistent with ADR-0014; (5) hygiene: no commented-out code; policies are pure and covered by `QuietHoursTests`/`DigestPolicyTests`.
- **Still not read**: `MessengerNotificationDispatchWorker` lines 1-100 and 260-396 (platform-Page send, failure mapping), `TelegramNotificationDispatchWorker` lines 1-40, `SmtpEmailSink`, `EmailRecipientPolicyOptions`, `EmailChannelServiceCollectionExtensions`; `NotificationsSettingsBody.razor` (one line); the other `Set*`/`Get*` handlers and DTOs; migrations; integration-test bodies (names and key lookups only); the Architecture tests that enforce tenant markers (relied on, not re-run).
- **Effort**: one session, no sub-agents, about 70 tool calls for the first pass and about 15 more after STOP 1; baseline `fast` build in the results section.
- **False-positive risks**: (1) AUD-NOTI-003's realised impact depends on production egress filtering, which is unconfirmed (the library behaviour is now measured); (2) AUD-NOTI-001 needs a race the single-container deployment makes unlikely — the defect is in the aggregate's state machine, the cost is hypothetical today; (3) 004–007 read policy documents that are explicitly proposals awaiting owner sign-off (`data-retention.md:215`); the findings are "built vs written", not "violated ruling"; (4) AUD-NOTI-006 may be intentional — DEC-137 predates the two record types; (5) 14-key count is a grep for the literal string under `src/BuildingBlocks` — a key registered under a different spelling would be missed; (6) the dead-code scan counts name references across `src`/`tests` with a control; a type resolved purely by reflection would show as unreferenced.
- **Retractions during the audit**: an `// Arrange` finding (matched `// Actor …`); a "dead code" claim for the closed-actions handler (planned consumer in the UI spec); a "class unreferenced" hit for `NotificationsInfrastructureExtensions` (consumed through its method).
- **Not run in cloud**: `./dev.ps1 ci`; Testcontainers integration suites (not needed for the unit-level reproductions; the integration-only findings are marked unverified).

## Baseline and reproduction results

**Environment** — cloud VM, Linux 6.18; .NET SDK `10.0.300` (matches `global.json`, `rollForward: disable`); `pwsh` was **not** in the image (as `docs/process/cloud-agents.md` records) and was installed with `dotnet tool install --global PowerShell` → 7.6.9.

**Baseline** — `main` @ `eb74c5d`, no code changes on the audit branch:

| Step | Result |
|---|---|
| `pwsh -c "./dev.ps1 fast"` | `Build succeeded.` 0 warnings, 0 errors; `Time Elapsed 00:04:53` (wall 6 m 13 s including the cold restore). `fast` is build-only. |
| `dotnet test tests/Unit/FlowOS.Tests.Unit.Notifications.Domain --no-build` | `Passed! Failed: 0, Passed: 135, Skipped: 0, Total: 135` |
| `…Notifications.Application --no-build` | `Passed! Failed: 0, Passed: 134, Skipped: 0, Total: 134` |
| `…Notifications.Infrastructure --no-build` | `Passed! Failed: 0, Passed: 61, Skipped: 0, Total: 61` |

**Reproductions** — branch `fix/notifications-repro-tests-8612`, commit `66656dd`, three new files, no production code. `dotnet format whitespace --verify-no-changes` on them exits 0 (a deliberately misformatted control file exits 2, so the check can fail).

| Finding | Test | Result |
|---|---|---|
| AUD-NOTI-001 | `NotificationRequestAuditReproTests.MarkFailed_OnAnUndeliverableRow_IsRefused_AndTheRowStaysUndeliverable` | **fails** — `Assert.False() Failure, Expected: False, Actual: True` |
| AUD-NOTI-002 | `NotificationPreferenceMandatoryAuditReproTests.SetNotificationPreference_OptingOutOfATransactionalType_…` | **fails** — `No exception was thrown` |
| AUD-NOTI-002 | `…SetPlatformNotificationPreference_OptingOutOfATransactionalType_…` | **fails** — `No exception was thrown` |
| AUD-NOTI-003 | `PushSubscriptionEndpointAuditReproTests.Register_RefusesAnEndpointThatIsNotAnHttpsPushServiceUrl` × 8 (`http://push.example`, `http://169.254.169.254/…`, `https://169.254.169.254/…`, `https://127.0.0.1:8080`, `https://localhost`, `https://10.0.0.5`, `ftp://…`, `not a url`) | **8 fail** — `No exception was thrown` |
| controls | 5 in Domain (`Control_MarkFailed_OnARequestedRow_…`, `Control_MarkUndeliverable_OnASentRow_…`, 3 × `Control_Register_AcceptsAnHttpsPushServiceUrl`), 3 in Application (fixture classification, Operational opt-out stored, mandatory flag honoured) | **8 pass** |

Totals with the reproductions: Domain 149 tests (9 failed = 1 + 8, all `KnownDefect`), Application 139 (2 failed, both `KnownDefect`). No other test changed state. The failing tests are tagged `[Trait("KnownDefect", "AUD-NOTI-NNN")]` and are neither skipped nor commented out.

**Sender-path reproduction (added after STOP 1)** — commit `973e807`, `tests/Unit/FlowOS.Tests.Unit.Notifications.Infrastructure/VapidWebPushSenderEndpointAuditReproTests.cs`. A recording `HttpClient` fake is injected into `WebPushClient`; nothing touches the network. `SendAsync_DoesNotIssueARequestToAnEndpointThatIsNotAPublicHttpsPushService` × 5 (`http://push.example/…`, `https://169.254.169.254/…`, `https://127.0.0.1:8080/…`, `https://10.0.0.5/…`, `https://[::1]/…`): **5 fail** (`Assert.Empty() Failure: Collection was not empty` — a request to each was issued). Controls × 2 (`fcm.googleapis.com`, `updates.push.services.mozilla.com`): **pass**, one request each, outcome `Sent`. Infrastructure project 61 → 68 tests, 5 failing, 63 passing. This also measures that `web-push-csharp` 1.0.13 applies no filtering of its own. `dotnet format whitespace --verify-no-changes` exits 0.

**Not reproduced (reported as unverified above):** 004, 005, 006, 007 (no code exists to fail, or PostgreSQL needed), 012, 013, 020, 019 (read in code only), and the DNS-rebinding half of 003 (no resolver seam) (two-context concurrency on PostgreSQL), and all S3 documentation findings.

**Not run in this audit:** `./dev.ps1 ci` (blocked hosts), the full `./dev.ps1 test` (run at the end of Stage 4), the Testcontainers integration projects, Architecture tests.

## Session environment — what was present, what ran

Measured in this session (cloud VM, `CLAUDE_CODE_REMOTE=true`):

| Tool | State | Note |
|---|---|---|
| .NET SDK | present, `10.0.300` = `global.json` pin | NuGet cache was **empty** at the start (0 packages) → cold restore, 4 m 53 s build |
| `pwsh` | **missing** — `command -v pwsh` empty and `~/.dotnet/tools` empty before I installed it | No `scripts/cloud/*.sh` installs it (search: no `pwsh`/`powershell` hit). Installed with `dotnet tool install --global PowerShell` (7.6.9, ~7 s). It lands in `~/.dotnet/tools`, which is **not on `PATH`** in a new shell — every command that needs it must prepend it. Missing again, exactly as `docs/process/cloud-agents.md` records for the smoke run |
| `flowos` | missing (expected: private flowos-ops source) | not needed; not run |
| `gh` | present; `gh api` REST used for the issue read, PR-existence check | `gh issue`/`gh pr` not used (blocked) |
| `docker`/`dockerd` | binaries present; the daemon was **already up** when first checked (pid 715, log `/tmp/dockerd.log`, i.e. started by the `SessionStart` hook via `scripts/cloud/start-docker.sh`) | I did not start it and did not check it at session start |
| `git`, `python3`, `node` | present | python used only for text edits and a reference scan |

**Ran:** `./dev.ps1 fast` (baseline, `main` tree); `dotnet test … --no-build` on the three Notifications unit projects (baseline); `dotnet test` on the same projects with the reproductions; `dotnet format whitespace --verify-no-changes` on every new file (with a negative control); `gh api` read-only calls.
**Did not run:** `./dev.ps1 ci` (blocked hosts); the Testcontainers integration projects; `tests/Architecture`; `flowos` anything; `gh issue`/`gh pr`. Stage 4 results are in the STOP 2 report.

## Maintainer decisions at STOP 1 (2026-10-26)

1. I3 → **S1, P1**; note "egress filtering unconfirmed"; fix: https only, reject loopback/link-local/private/reserved, re-validate the resolved IP at send time (DNS rebinding); sender-path reproduction added.
2. Stage 4 approved on `task/notifications-test-gaps-8612`, excluding anything I1–I3 will change; the `PlatformNotificationPreference` mandatory test is aggregate-only ("guard fires when told the type is mandatory") — the caller defect stays in I2.
3. I5 is the maintainer's decision, not assumed: *are `NotificationRequest`, `PushSubscription` and `ActionItem` intentionally outside the DEC-137 merge?*
4. I4 stays blocked on the owner ruling, shared with Payments.
5. Read-only completion of the partly read files, statuses updated, pushed, no PR (this revision).

## Stage 4 results (branch `task/notifications-test-gaps-8612`, commit `b51ccb7`)

Scope per the maintainer: the `enforced-untested` rows (AUD-NOTI-017), excluding anything I1–I3 will change; the `PlatformNotificationPreference` test is aggregate-only. 37 new tests, synchronous, no mocking framework, no production code changed.

| Row | Tests (new file) | Guard removed locally → result |
|---|---|---|
| 1b duplicate at aggregate | `NotificationRequestGuardTests` | `if (duplicateRequest) throw` removed → 1 test fails |
| 5 `TenantId` view, studio-less | same | getter made non-throwing → fails |
| 6 `Sent` never regresses | same (`MarkFailed`/`MarkSent` on a Sent row) | each Sent-guard removed → its test fails |
| 7 attempt-key set | same (`MarkSent` same key; key spent by a failed attempt) | key guard removed → the shared-key test fails. The plain same-key-twice test stays green by design: the status guard masks it, so the key guard is observable only through the shared-key case (which also pins the AUD-NOTI-020 coupling) |
| 19 push keys | `PushSubscriptionErrorKeyTests` (actor, 4 fields × over/at limit, Refresh) | actor guard, whole length guard, endpoint off-by-one, device clause removed → each caught |
| 11b platform mandatory guard (aggregate only) | `PlatformNotificationPreferenceTests` | Create guard, Set guard, event removed → each caught |
| 13 `PlatformQuietHours` | `PlatformQuietHoursTests` | validate-after-mutate reorder, two events, `ActiveWindow` always-on → each caught |
| `PlatformDigestPreference` | `PlatformDigestPreferenceTests` | both events removed → each caught |
| `notification.not_found` ×3 + tenant isolation | Application `MarkNotificationNotFoundTests` (+ owning-tenant control) | key changed in each handler → 2 tests fail per handler; handler passing a null tenant → caught only by the control (the fake enforces the tenant filter; the real repository filter is covered by an integration test not run here) |

**21 mutations, 21 caught, production tree restored (`git status` clean for `src`).**

**Deliberately excluded** (the fixes for I1–I3 change them): `MarkFailed`/`MarkSent` on an `Undeliverable` row; handler-level mandatory preferences; push endpoint validation.

**Counts:** Domain 135 → 165, Application 134 → 141 (Infrastructure unchanged at 61 on this branch). `dotnet format whitespace --verify-no-changes` exit 0; `./dev.ps1 fast` exit 0 (0 warnings, 0 errors, 2 m 45 s).

**Full `./dev.ps1 test` on this branch (exit 1, 13 m 34 s wall):** 61 projects green — 17 440 passed, 0 failed, 1 skipped (not in a Notifications project; not mine) — and 6 projects red: `Integration.Booking.Domain`, `Attendance.Domain`, `Notifications.Domain` (28 of 60), `Integrations.Domain`, `Migrations` (80 of 80), `Integration.TestKit` — **157 failures, all one error**: `DockerApiException … failed to resolve reference "docker.io/library/postgres:16-alpine"` (Testcontainers cannot pull the image through the cloud network). 157 pull errors = 157 failures, so no assertion failed in them; they did not run. The step printed `[container suites INCLUDED] … docker-socket`. Not caused by this work (unit-test-only changes), but equally **not proven green here**: those suites need an environment that can pull `postgres:16-alpine` (local or GitHub CI).
