# Notifications audit — proposed issues (#8612)

Trace ID: AUD-NOTI

Final bodies, ready to create locally with `flowos issue create` (cloud sessions cannot — `gh issue` is blocked, `docs/process/cloud-agents.md`). **Priorities, severities and milestones are proposals; the maintainer decides.** Nothing here has been created.

Grouping rule: one issue, one reason (`AGENTS.md` → *A task is finished by its PR…*). Findings that share a reason share an issue; AUD-NOTI-014, 016 and 018 are reported in the audit and need no issue; AUD-NOTI-017 is closed by the Stage 4 branch `task/notifications-test-gaps-8612`, not by an issue.

| # | Type | Title | Findings | Proposed priority |
|---|---|---|---|---|
| I1 | Bug | An `Undeliverable` notification can be moved back to `Failed` and re-polled | 001 | P2 |
| I2 | Bug | Opting out of a mandatory (Transactional) notification is stored and answered 200 | 002 | P2 |
| I3 | Bug (security) | Web Push endpoint is an unvalidated URL the server later calls | 003 | **P1, S1** (maintainer ruling, STOP 1) |
| I4 | Task | Notifications personal-data lifecycle: erasure, retention, and a collision-free anonymise | 004, 005, 007 | P2 — **blocked** on the owner ruling, shared with Payments (`data-retention.md:215`) |
| I5 | Task | Decision needed: are `NotificationRequest`, `PushSubscription` and `ActionItem` intentionally outside the DEC-137 merge? | 006 | P2 — decision first, no answer assumed |
| I6 | Task | Register the 14 unregistered Notifications error keys and guard the registry | 008 | P3 |
| I7 | Task | Reconcile Notifications invariants and docs with what is enforced | 009, 010, 015 | P3 |
| I8 | Task | Notifications concurrency hardening: push registration race, attempt-key idempotency | 012, 013, 020 | P3 |
| I9 | Task | ActionItem: mirror the studio-less `client:` refusal, scope resolution by tenant (decision first) | 011 | P3 |
| I10 | Task | Dispatch workers: unmapped sender exceptions never reach `MarkFailed`; `FailureCode` can be free text | 019 | P3 |

Common fields, unless stated: **Project** FlowOS Roadmap · **Target milestone** M5 - Practitioner Platform (same as #8612) · **Parent relation** https://github.com/DMykhalchenko/FlowOS/issues/8594 (proposal — re-parent if the audit epic is not the right home) · labels `domain:notifications` plus the type/priority/severity shown.

Reproduction tests already exist for I1–I3 on `fix/notifications-repro-tests-8612` (commits `66656dd`, `973e807`). The implementing PR takes them from there and **removes the `KnownDefect` trait when the test turns green**.

---

## I1

**Title:** `[Bug] An Undeliverable notification can be moved back to Failed and re-polled`
**Labels:** `type:bug`, `priority:P2`, `severity:S2`, `domain:notifications`

### Priority
P2 (proposal)

### Severity
S2 — real debt with a concrete cost; the trigger needs two dispatch attempts racing for one row, which the single-container deployment makes unlikely, so no S1.

### Environment
Domain/aggregate behaviour; reproduced in the unit project, no environment needed. Observed on `main` @ `eb74c5d`.

### Module/feature
Notifications — `NotificationRequest` state machine.

### Affected issue / relation (optional)
Introduced with #6412 (the `Undeliverable` status). Found by #8612 (AUD-NOTI-001).

### Steps to reproduce
1. `NotificationRequest.Create(tenant, Email, "booking.confirmed", "actor:<guid>", "booking:1", true, false)`.
2. `MarkUndeliverable("attempt-1", "notification.recipient_has_no_address", t)` → returns `true`, status `Undeliverable`.
3. `MarkFailed("attempt-2", "email.smtp_error", t+1m, willRetry: true)`.

Test: `NotificationRequestAuditReproTests.MarkFailed_OnAnUndeliverableRow_IsRefused_AndTheRowStaysUndeliverable`.

### Expected behavior
Step 3 returns `false`; the row stays `Undeliverable`, `WillRetry == false`, `RetryCount == 0`, no `NotificationFailed` event. `Undeliverable` is terminal — `NotificationDeliveryStatus.cs` says nothing "WILL ever retry it, and nothing COULD" (#6412).

### Actual behavior
Step 3 returns `true`: status `Failed`, `WillRetry == true`, `RetryCount == 1`, a `NotificationFailed` event after a `NotificationUndeliverable` one. `GetDueForDeliveryAsync` (`Infrastructure/Persistence/NotificationRepository.cs:35-58`) selects `Failed && WillRetry && RetryCount < max`, so a recipient with no address is retried, and #6412's separation of "expected no-address outcome" from "delivery failure" is lost. Cause: `MarkFailed`/`MarkSent` guard only `Status == Sent` (`Domain/Entities/NotificationRequest.cs:176, 201`).

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-agnostic (any tenant; also the studio-less case, DEC-366).

### Trace IDs
AUD-NOTI-001

### Broken Invariant
Undeliverable is terminal (matrix row 8 of `docs/audit/notifications-audit.md`) — not in `docs/domain/invariants.md`; add it there as part of the fix.

### Regression Test Needed
Yes — take the failing test above from `fix/notifications-repro-tests-8612`; add `MarkSent` on an `Undeliverable` row only if the maintainer rules it should also be refused.

### Design sources reviewed
`docs/audit/notifications-audit.md`; `Domain/Entities/NotificationRequest.cs`, `NotificationDeliveryStatus.cs`; `Infrastructure/Persistence/NotificationRepository.cs`.

### Attachments
Reproduction output: 1 failed (`Assert.False() Failure — Expected: False, Actual: True`), control `Control_MarkFailed_OnARequestedRow_RecordsTheFailure` passes.

---

## I2

**Title:** `[Bug] Opting out of a mandatory (Transactional) notification is stored and answered 200`
**Labels:** `type:bug`, `priority:P2`, `severity:S2`, `domain:notifications`

### Priority
P2 (proposal)

### Severity
S2 — the delivery gate masks the effect (`RequestNotificationCommand.cs:153`), but the stored state and the API answer are wrong.

### Environment
`main` @ `eb74c5d`; reproduced at handler level with in-memory repositories.

### Module/feature
Notifications — preferences (`SetNotificationPreferenceHandler`, `SetPlatformNotificationPreferenceHandler`).

### Affected issue / relation (optional)
#2859/#2860 (taxonomy and preference centre). Found by #8612 (AUD-NOTI-002).

### Steps to reproduce
1. `PUT /…/preferences` (`Web/Notifications/NotificationEndpoints.cs:106-119`) with `NotificationType = "booking.confirmed"` (Transactional), `IsEnabled = false`. Or call `SetNotificationPreferenceHandler` with `IsMandatory: false` — what all three production callers pass (`NotificationsAdminClient.cs:432, 543`, `NotificationEndpoints.cs:118`).
2. Read the preferences back.

Tests: `NotificationPreferenceMandatoryAuditReproTests` — `SetNotificationPreference_…` and `SetPlatformNotificationPreference_OptingOutOfATransactionalType_IsRefused_WhateverTheCallerFlagSays`.

### Expected behavior
Refused with `notification.preference_update_denied`; nothing stored. A Transactional type is "always-on by definition" (`RequestNotificationCommand.cs:148-153`; the preference UI shows no toggle, `NotificationsSettingsBody.razor:332`).

### Actual behavior
200 OK and a stored row reading disabled. The aggregates' guard (`NotificationPreference.cs:55, 69`; `PlatformNotificationPreference.cs:70, 84`) takes the "mandatory" fact from the caller, and no production caller ever sets it. A comment at `RequestNotificationCommand.cs:133-134` relies on that guard.

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Both the tenant-scoped and the platform-scoped (`actor:`) preference.

### Trace IDs
AUD-NOTI-002

### Broken Invariant
"A mandatory preference cannot be disabled" (matrix rows 11a–11c).

### Regression Test Needed
Yes — the two failing tests; the controls (`Control_…`) stay.

### Design sources reviewed
`docs/audit/notifications-audit.md`; the two preference aggregates, `SetNotificationPreferenceCommand.cs`, `SetPlatformNotificationPreferenceCommand.cs`, `NotificationTaxonomy.cs`, `NotificationEndpoints.cs`, `NotificationsAdminClient.cs`.

### Attachments
Proposed fix: derive "mandatory" inside the handlers from `NotificationTaxonomy.Classify(type).IsOptOutable`; delete the caller flag or keep it as an extra restriction only.

---

## I3

**Title:** `[Bug] Web Push endpoint is an unvalidated URL the server later calls (SSRF)`
**Labels:** `type:bug`, `priority:P1`, `severity:S1`, `domain:notifications`, security review

### Priority
P1 (maintainer ruling, STOP 1, 2026-10-26)

### Severity
S1 (maintainer ruling; audited as S2). **Egress filtering unconfirmed** — whether production blocks outbound traffic to internal and metadata addresses is not visible from the repository. The defect stands without it: the application must not rely on the network to refuse what it should refuse.

### Environment
`main` @ `eb74c5d`; both reproductions are unit-level and need no environment.

### Module/feature
Notifications — Web Push (`PushSubscription`, `POST /api/push/subscribe`, `VapidWebPushSender`).

### Affected issue / relation (optional)
#7454/#7455 (Web Push). Found by #8612 (AUD-NOTI-003).

### Steps to reproduce
1. As any signed-in person, `POST /api/push/subscribe` with `endpoint = "https://169.254.169.254/latest/meta-data/"` (or `https://10.0.0.5/internal`, `https://127.0.0.1:8080/hook`, `https://[::1]/hook`, `http://…`), any `p256dh`/`auth`. `PushEndpoints.cs:30-48` checks only non-blank; `PushSubscription.cs:67-84` only length.
2. Cause a notification for yourself on the `WebPush` channel; `VapidWebPushSender.cs:26-33` builds the subscription from the stored URL and sends.

Tests (branch `fix/notifications-repro-tests-8612`):
- registration: `PushSubscriptionEndpointAuditReproTests.Register_RefusesAnEndpointThatIsNotAnHttpsPushServiceUrl` — 8 rows (commit `66656dd`);
- sender path: `VapidWebPushSenderEndpointAuditReproTests.SendAsync_DoesNotIssueARequestToAnEndpointThatIsNotAPublicHttpsPushService` — 5 rows, recording `HttpClient` (commit `973e807`).

### Expected behavior
Layered, per the maintainer's specification:
1. **https only.**
2. **Reject loopback, link-local, private and reserved ranges** (IPv4 and IPv6: `127.0.0.0/8`, `::1`, `169.254.0.0/16`, `fe80::/10`, `10/8`, `172.16/12`, `192.168/16`, `fc00::/7`, `100.64/10`, `0.0.0.0/8`, multicast/reserved, IPv4-mapped IPv6 forms) and `localhost`-style names — in `PushSubscription.Register` and `Refresh` (`push_subscription.endpoint_invalid`, registered per I6).
3. **Re-validate the resolved IP at send time**, not only at registration, so a public host name that later resolves (or re-resolves) to a private address is refused — DNS rebinding.
4. Optional defence in depth: allow-list of known push-service hosts.

### Actual behavior
Accepted and stored; the sender issues the request. Measured: `web-push-csharp` 1.0.13 passes all 5 non-public endpoints to the HTTP layer unchanged (5 of 5 requests issued). The server POSTs an encrypted body with a signed VAPID `Authorization` header. The response body is not returned, but the outcome is observable: 404/410 deletes the row (`VapidWebPushSender.cs:41-45`), anything else retries — a blind probe of the internal network. An unreachable internal address additionally produces an exception the sender does not map (see I10).

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Platform-scoped (`IPlatformOwned`); the caller is any authenticated person, in any or no studio.

### Trace IDs
AUD-NOTI-003

### Broken Invariant
Not covered by a documented invariant — add "a push endpoint is an https URL of a public push service, checked at registration and again at connection" (matrix row 20).

### Regression Test Needed
Yes — both failing suites; the controls (3 registration rows, 2 sender rows) must stay green. Add a connection-time test with a fake resolver. Run `/security-review` on the fix.

**Sketch for step 3 (not reproduced at unit level — no resolver seam today):** register the push `HttpClient` with a `SocketsHttpHandler` whose `ConnectCallback` resolves `context.DnsEndPoint.Host` itself, rejects any resolved address in the ranges above, and connects a `Socket` to the **validated address** (so the address checked is the address used — no second lookup between check and connect). Disable redirects (`AllowAutoRedirect = false`: a 3xx from a public host must not lead to a private one). Inject the resolver (`Func<string, CancellationToken, Task<IPAddress[]>>`) so a test can return `10.0.0.5` for `push.example` and assert no connection is attempted. The same guard class can serve step 2's range check, so registration and connection cannot disagree.

### Design sources reviewed
`docs/audit/notifications-audit.md`; `PushEndpoints.cs`, `PushSubscription.cs`, `SubscribePushCommand.cs`, `VapidWebPushSender.cs`, `WebPushChannelServiceCollectionExtensions.cs`, `WebPushNotificationDispatchWorker.cs`.

### Attachments
Reproduction output: registration 8 failed (`No exception was thrown`); sender path 5 failed (`Assert.Empty() Failure: Collection was not empty`); 5 controls pass.

---

## I4

**Title:** `[Task] Notifications personal-data lifecycle: erasure, retention, and a collision-free anonymise`
**Labels:** `type:task`, `priority:P2`, `domain:notifications`, `status:blocked`
**Blocked on:** the owner ruling on the sentinel design and retention (`data-retention.md:215-227`) — **shared with Payments**, which holds the same table's `Order`/`Payment`/`StoredPaymentMethod` rows. Do not start before the ruling; the first definition-of-done item is the ruling itself.

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594 (proposal)

### Task objective
Close the gap between `docs/architecture/data-retention.md:245-246` (written) and the module (nothing built): an account deletion must leave no Notifications data of the person, and notification history must not live forever. Three findings, one reason:
- **AUD-NOTI-004** — no `PrivacyRequestCompleted` (`AccountDeletion`) consumer in Notifications, unlike Conversations (`Web/Conversations/ConversationsAccountErasureHandler.cs:21`), Booking notes and Relationships. `PushSubscription` and `ActionItem` are missing from the retention table.
- **AUD-NOTI-005** — the planned "replace `RecipientRef` with a sentinel" collides with `ux_notification_requests_inapp_correlation` (no status filter, `NotificationsDbContext.cs:174-180`) and `ux_action_items_recipient_type_subject` (`:60-66`) as soon as two recipients of one fan-out (e.g. a release note: one in-app row per person, same correlation key — `ReleaseNotePublishedNotificationHandler.cs:27`) share the sentinel.
- **AUD-NOTI-007** — `notification_requests.parameters` holds third-party names and free text (`BookingHostNotifiedNotificationHandler.cs:176`, `PaymentHostNotificationHandler.cs:191, 199`, `SessionInterestRequestedNotificationHandler.cs:127, 130`, `CollaborationRecommendedNotificationHandler.cs:151, 157`) and nothing deletes a row (retention recommendation: 6–12 months, `data-retention.md:21`). Erasing by recipient does not reach rows where the erased person is the *subject* (e.g. a host's "new booking by <client>").

### Definition of done for this task
- [ ] The owner rules on the sentinel design (`data-retention.md:215-227`) — per-person tombstone vs. delete-for-in-app/pending rows — and on whether the 6–12 month recommendation becomes a rule.
- [ ] `data-retention.md` table covers `PushSubscription`, `ActionItem`, `TenantNotificationDefaults`, names `Parameters`, and corrects the "holds no raw contact info" claim.
- [ ] A Notifications consumer of `PrivacyRequestCompleted`/`AccountDeletion` erases or anonymises every person-keyed row, idempotently under at-least-once delivery; integration-tested on PostgreSQL including two recipients of one fan-out.
- [ ] A retention sweep (hosted worker, bounded batches) for `notification_requests`, per the ruling.
- [ ] Rows about an erased *client* (CRM `ClientDataErased`) are scrubbed of the subject's name/note, not only rows addressed to them.

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Trace IDs
AUD-NOTI-004, AUD-NOTI-005, AUD-NOTI-007

### Design sources reviewed
`docs/audit/notifications-audit.md`; `docs/architecture/data-retention.md` (§135-170, 215-256); `NotificationsDbContext.cs`; `Web/Conversations/ConversationsAccountErasureHandler.cs`.

### Command/Query Scope
New outbox consumer and retention worker; `NotificationRequest`/`ActionItem`/`PushSubscription` erase or anonymise commands. Unverified at runtime (no code exists to fail).

---

## I5

**Title:** `[Task] Decision needed: are NotificationRequest, PushSubscription and ActionItem intentionally outside the DEC-137 merge?`
**Labels:** `type:task`, `priority:P2`, `domain:notifications`, `decision-needed`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594 (proposal)

### Task objective
**Answer one question, then build only what the answer requires. The audit does not assume the answer.**

*Are `NotificationRequest`, `PushSubscription` and `ActionItem` intentionally outside the DEC-137 account-merge scope?*

Facts (AUD-NOTI-006): DEC-137's table (`docs/domain/decision-log.md`, §4) lists only "notification preferences — survivor's win; the retired account's are dropped", and `DropNotificationPreferencesOnMergeHandler` does exactly that. Three person-keyed record types are not mentioned: `NotificationRequest` (`RecipientRef = actor:<retired>`), `PushSubscription` (`ActorId`; DEC-264, #7454) and `ActionItem` (`RecipientRef = actor:<retired>`; DEC-361). What follows if they are left: the survivor does not see the retired account's inbox history or open action items (readers use the survivor's refs, `ActionItemReader`); the retired account — kept, disabled — keeps live device endpoints. What is *not* known: whether that is the intent. DEC-137 predates `PushSubscription` and `ActionItem`.

### Definition of done for this task
- [ ] The maintainer answers the question above in a DEC entry that amends DEC-137 §4 — for each of the three record types: **move**, **drop**, or **leave on purpose** (with the reason).
- [ ] If any answer is *move* or *drop*: the Notifications merge step handles it, idempotently on redelivery, with unit tests per record type. If all three are *leave*: no code, the DEC entry and `aggregates.md` say so.

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Trace IDs
AUD-NOTI-006

### Design sources reviewed
`docs/audit/notifications-audit.md`; DEC-137; `DropNotificationPreferencesOnMergeHandler.cs`; `Web/Notifications/PlatformAccountsMergedNotificationPreferenceHandler.cs`.

### Command/Query Scope
None until the decision. Unverified (a handler contract would have to be invented to write a failing test).

---

## I6

**Title:** `[Task] Register the 14 unregistered Notifications error keys and guard the registry`
**Labels:** `type:task`, `priority:P3`, `domain:notifications`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594 (proposal)

### Task objective
Fourteen error keys thrown by this module have no entry under `src/BuildingBlocks` (zero hits), so `DomainErrorLocalizer.Localize` returns `"Error: <code>"` (`DomainErrorLocalizer.cs:759-765`) and `HttpStatusFor` falls to 422. The Web client's `TryLocalize` fallback (#2708) hides the code from people, but the specific message is lost, and the architecture localizer test works from `DomainErrorCodes` constants (`DomainErrorLocalizerTests.cs:172, 218`; read in part), so a thrown literal is not visibly covered by it. AUD-NOTI-008. Keys: `notification.preference_update_denied`, `notification.quiet_hours_empty_window`, `notification.quiet_hours_invalid_timezone`, `notification.tenant_id_not_applicable_for_studioless_request`, `notification.email_mailbox_rejected`, `notification.email_address_invalid`, `notification.email_plaintext_required`, `notification.email_reply_to_invalid`, `action_item.recipient_required`, `action_item.subject_required`, `action_item.deadline_before_visible`, `action_item.space_recipient_tenant_mismatch`, `push_subscription.actor_required`, `push_subscription.field_too_long` (+ the key I3 adds).

### Definition of done for this task
- [ ] Each key has a `DomainErrorCodes` constant, uk and en text, and a field mapping (`DomainErrorFields`).
- [ ] An architecture test fails when a Notifications source file throws a dot-keyed `InvalidOperationException` whose key is not registered.
- [ ] Domain tests assert the exact keys named above (overlaps the Stage 4 branch — coordinate).

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Trace IDs
AUD-NOTI-008

### Design sources reviewed
`docs/audit/notifications-audit.md`; `DomainErrorLocalizer.cs`, `DomainErrorCodes.cs`, `DomainErrorFields.cs`; `NotificationsAdminClient.cs`.

### Command/Query Scope
BuildingBlocks error registry + one architecture test; no behaviour change.

---

## I7

**Title:** `[Task] Reconcile Notifications invariants and docs with what is enforced`
**Labels:** `type:task`, `priority:P3`, `domain:notifications`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594 (proposal)

### Task objective
Documentation says things the code does not, and the code enforces things no document names (AUD-NOTI-009, 010, 015):
- `invariants.md:906-920` lists two invariants; about twenty rules are enforced (matrix rows 3–19). INV-NTF-002 promises a "valid configured channel and template": the channel half is really "the recipient/studio allows it" (`RequestNotificationCommand.cs:144-185`) under the key `channel_not_configured`; template validity is not checked by design (`NotificationTaxonomy.cs:13`); `notification.template_not_found` (`commands-and-queries.md:366, 1082`) exists nowhere. INV-NTF-001 says duplicates "must be prevented", while `domain-event-outbox.md:158-164` records the accepted at-least-once duplicate.
- `events.md` documents 3 of 12 module events; the other nine are absent.
- `commands-and-queries.md:354-362` and `traceability-matrix.md:110` list commands that do not exist (`PrepareNotification`, `RetryNotification`, `GetNotificationById`, `GetFailedNotifications`); the lifecycle omits `Undeliverable`.
- `notification-architecture.md:14` and decision-log D14-H7 call `ActionItem` tenant-owned; it is `INullableTenantOwned` (DEC-361).
- `src/Modules/Notifications/README.md` still describes the #26 baseline.

### Definition of done for this task
- [ ] `invariants.md` Notifications section matches the enforced rules (add terminal `Undeliverable`, mandatory preference, studio-less actor, push endpoint once I1–I3 land), with the real keys.
- [ ] The maintainer decides whether to rename/split `notification.channel_not_configured` (only two call sites name it — `NotificationsAdminClient.cs:328`, `ParticipantReminderSweeper.cs:227`; the rest log it through the generic domain-refusal branch) or only reword the invariant.
- [ ] `events.md`, `commands-and-queries.md`, `traceability-matrix.md`, `notification-architecture.md`, the module README corrected.

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Trace IDs
AUD-NOTI-009, AUD-NOTI-010, AUD-NOTI-015

### Design sources reviewed
`docs/audit/notifications-audit.md`; the docs named above.

### Command/Query Scope
Documentation only.

---

## I8

**Title:** `[Task] Notifications concurrency hardening: push registration race, attempt-key idempotency`
**Labels:** `type:task`, `priority:P3`, `domain:notifications`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594 (proposal)

### Task objective
Two places assume a single actor. (a) AUD-NOTI-012: `SubscribePushHandler` is check-then-insert (`SubscribePushCommand.cs:26-47`) against `ix_push_subscriptions_endpoint` (`NotificationsDbContext.cs:253`) with no `DbUpdateException` handling, unlike `NotificationRepository.TryAddAsync` and `ActionItemRepository.TryAddAsync`; two tabs posting the same endpoint leave the loser with a 500. Also unverified: EF's ordering of the remove-then-add of one endpoint in a single `SaveChanges` (the "device changed owner" branch). (b) AUD-NOTI-013: `_processedAttemptKeys` (`NotificationRequest.cs:14`) is not persisted and the row has no concurrency token, so the README's "idempotent attempt keys" holds only inside one loaded instance.

### Definition of done for this task
- [ ] Both behaviours are reproduced against PostgreSQL (Testcontainers) first — two contexts, same endpoint; two loads of one row with one attempt key — so the severity is measured, not assumed.
- [ ] Push registration treats the unique violation as "found the winner" and refreshes it.
- [ ] Either a concurrency token on `NotificationRequest` or a documented, tested statement that one dispatcher serialises attempts; the README claim is corrected either way.
- [ ] **Precondition if attempt keys are ever persisted (AUD-NOTI-020):** `DigestDispatchWorker` uses the constant key `{Id}:digest` for every attempt (`DigestDispatchWorker.cs:157, 169, 215, 225`). Once processed keys are remembered, the second digest attempt's `MarkFailed`/`MarkSent` is dropped, `RetryCount` never advances and a `Failed` + `WillRetry` row is re-sent every tick. Change the digest key to `{Id}:{RetryCount + 1}` in the same change, with a test that two consecutive digest failures advance `RetryCount` to 2.

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Trace IDs
AUD-NOTI-012, AUD-NOTI-013, AUD-NOTI-020

### Design sources reviewed
`docs/audit/notifications-audit.md`; `SubscribePushCommand.cs`, `PushSubscriptionRepository.cs`, `NotificationRequest.cs`, `NotificationsDbContext.cs`.

### Command/Query Scope
Infrastructure/Application only. Unverified at unit level (needs PostgreSQL).

---

## I9

**Title:** `[Task] ActionItem: mirror the studio-less client: refusal and scope resolution by tenant (decision first)`
**Labels:** `type:task`, `priority:P3`, `domain:notifications`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594 (proposal)

### Task objective
AUD-NOTI-011, ambiguous. (a) DEC-366 refuses a `client:` recipient with no studio on `NotificationRequest` (`NotificationRequest.cs:131-132`); `ActionItem.Create` accepts it (`ActionItem.cs:71` handles only `space:`) and no document states the rule for action items. (b) `ResolveActionItemsHandler` finds items by type/kind/subject id without a tenant (`ResolveActionItemsCommand.cs:27`, `ActionItemRepository.cs:71-77`); subject ids are GUIDs and callers are internal events, so no cross-tenant path was found, but the tenant is not part of the contract.

### Definition of done for this task
- [ ] The maintainer rules on (a) and (b) in `aggregates.md` (ActionItem invariants).
- [ ] If yes: the guard and the tenant parameter are added with tests (`action_item.studio_less_requires_actor_recipient`, proposed key, registered per I6).

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Trace IDs
AUD-NOTI-011

### Design sources reviewed
`docs/audit/notifications-audit.md`; `ActionItem.cs`, `ResolveActionItemsCommand.cs`, `ActionItemRepository.cs`, `docs/domain/aggregates.md:426-437`.

### Command/Query Scope
`ActionItem.Create`, `ResolveActionItemsCommand` (+ `IActionItemRepository`).

---

## I10

**Title:** `[Task] Dispatch workers: unmapped sender exceptions never reach MarkFailed; FailureCode can be free text`
**Labels:** `type:task`, `priority:P3`, `domain:notifications`

### Parent relation
https://github.com/DMykhalchenko/FlowOS/issues/8594 (proposal)

### Task objective
AUD-NOTI-019. Only `MarkFailed` advances `RetryCount`. The Email worker maps `ok == false` and `InvalidOperationException` (`EmailNotificationDispatchWorker.cs:144-173`); the Web Push worker maps the sender's three outcomes and `VapidWebPushSender` catches only `WebPushException` (`:41, 46`). Any other exception (an `HttpRequestException` or timeout from an unreachable endpoint, for instance) falls to the tick-level `catch (Exception)` that logs and continues (`EmailNotificationDispatchWorker.cs:85`, `WebPushNotificationDispatchWorker.cs:62`, `TelegramNotificationDispatchWorker.cs:74`, `DigestDispatchWorker.cs:69`), so the row stays `Requested` and is retried every 30 s with no ceiling — the failure #4133 fixed for one exception type on the digest path. Separately, `ex.Message` of an `InvalidOperationException` is stored as `FailureCode` unvalidated (`EmailNotificationDispatchWorker.cs:164-172`; `DigestDispatchWorker.cs:147-148`) into a 128-character column (`NotificationsDbContext.cs:96`). Reachability depends on what the senders can throw; not reproduced.

### Definition of done for this task
- [ ] Per channel, a test that a sender throwing an unmapped exception results in `MarkFailed` with a fixed code and a bounded `willRetry`, and that `RetryCount` reaches the ceiling.
- [ ] `FailureCode` is recorded only when `DomainErrorLocalizer.IsDomainErrorCode(ex.Message)`; otherwise a fixed code.
- [ ] Coordinate with I3: the connection-time guard raises a typed refusal that maps to `MarkUndeliverable`/`MarkFailed(willRetry: false)`, not an unmapped exception.

### Target milestone
M5 - Practitioner Platform (proposal)

### Project
FlowOS Roadmap

### Trace IDs
AUD-NOTI-019

### Design sources reviewed
`docs/audit/notifications-audit.md`; the four dispatch workers, `VapidWebPushSender.cs`, `SmtpEmailSender.cs`.

### Command/Query Scope
Web workers (composition layer) only.
