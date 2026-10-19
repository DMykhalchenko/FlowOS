# Notifications of a Class With No Studio — Design Note

Trace IDs: DEC-364, D42-W3, D24-Q15, DEC-361
Status: **DESIGN NOTE — no code.** Written on 2026-10-17 on the owner's ruling of 23:15 (team chat): the reminder and the closed-class emails for a class with no studio are **required** before `Release.Attendance.StudioLessOccurrence` is switched on; the sender is the teacher (D42-W3); a `NotificationRequest` without a tenant follows `ActionItem` (`INullableTenantOwned`, D24-Q15). Everything below is a proposal for a review by another agent and the owner's word; **nothing here is decided**.
Author: Zenbook. **Reviewer: another agent, not the author.**

Method: every number and `file:line` below was read from `main` on 2026-10-17 with `grep` or by opening the file. A number marked *(lower bound)* is a regex count and the real one is not smaller. What was not measured is said in §7.

## 1. The question

A teacher with no studio now gets an occurrence for their class (DEC-364). When it is not closed on time the teacher is not reminded, and when it closes nobody is told that the closing form is waiting, because both emails are `NotificationRequest`s and a `NotificationRequest` has a tenant. The owner ruled that shipping without them is not accepted. How does a notification exist with no tenant, without loosening what the tenant protects for a studio's notifications?

## 2. What exists

- `NotificationRequest : ITenantOwned` with a non-null `TenantId` (`NotificationRequest.cs:10,16`), set by the private constructor and by `Create(TenantId …)`. Four events carry the tenant: `NotificationSent`, `NotificationFailed`, `NotificationUndeliverable` (raised at `NotificationRequest.cs:175,:201,:226`) and `NotificationRequested` (`:132`).
- The tenant reaches 60 files of the Notifications module (files containing `TenantId`, *lower bound*) and 39 files outside it use `RequestNotificationCommand` or `NotificationRequest` (*lower bound*).
- `INotificationRepository` has 8 methods taking a `TenantId tenantId` parameter (count of `TenantId tenantId` in the file). The delivery side does **not** enumerate per tenant: `GetDueForDeliveryAsync(channel, maxRetryCount, batchSize)` takes no tenant, so a row without a tenant is picked up by the existing workers.
- **Where `RequestNotificationHandler` really needs the tenant** (`RequestNotificationCommand.cs`): (1) the two duplicate guards, `ExistsForCorrelation` and `ExistsAnyStatusForCorrelation` (`:94,:96`); (2) a CLIENT-addressed recipient's stored preference (`:167`); (3) the studio's notification defaults, in two places (`:180`, quiet hours at `:256`); (4) the persisted `TenantId` and the events. For an **actor**-addressed recipient the preference is already the person's own, platform-scoped (`:159`), and quiet hours already fall back to `PlatformQuietHoursDefault.Window` (`:257`). So the part of the handler that matters here already works without a studio; the studio defaults are the only input a null tenant removes.
- **Two database guards include the tenant**: the unique index `ux_notification_requests_pending_correlation` (filtered `status = 1`, columns tenant, recipient, correlation, channel, template) and the in-app twin of it without the filter (`NotificationsDbContext.cs:147` and `:176`, `ux_notification_requests_inapp_correlation`). A unique index treats NULLs as distinct, so with a null tenant both stop guarding unless they become `NULLS NOT DISTINCT` — the same hole DEC-364 item 2 closed for `ActOccurrence`.
- **`ActionItem` is the pattern the owner named**: `INullableTenantOwned`, `TenantId?`, recipient-keyed (`RecipientRef`), unique per (tenant, recipient, type, subject) with `AreNullsDistinct(false)` (`NotificationsDbContext.cs:59–63`; `ActionItem.cs:6–14`). It lives in the same module and the same `DbContext`.
- **Both producers already address the person**, not a client row: the class-closed email goes to `actor:<id>` with template `attendance.class.closed` (`ClassClosedNotificationAdapter.cs:80–86`), and the unclosed reminder resolves actors (`UnclosedOccurrenceReminderSweeper.cs`, template `attendance.occurrence_needs_closing`). What they take from the tenant is *which* people (the studio's roster and bookers) and a studio name for the text.

## 3. The proposal

**Same shape as DEC-364, in the same order, so that there is never a state in which a null-tenant request can be created while a consumer still assumes a tenant.**

- **(a) The decision.** A DEC naming `NotificationRequest` as `INullableTenantOwned` (not `ITenantOwned`), and a row for it in the scope text of `AGENTS.md`; guarded by `TenantOwnershipCoverageTests` like `ActionItem`. The owner already ruled the shape; this records it.
- **(b) The aggregate and the storage.** `TenantId?` on `NotificationRequest`; a migration making `tenant_id` nullable; both unique indexes rebuilt `NULLS NOT DISTINCT`, each with its own control test on a real PostgreSQL (the index without the clause lets the duplicate in), as `ActionItemUniquenessTests` and `ActOccurrenceStudioLessTests` do. The `Down` refuses while a NULL row exists (DEC-364's lesson, #7945).
- **(c) The events and their consumers.** The four events carry `TenantId?`; every consumer is null-aware — one that needs a tenant skips a null-tenant event, one that addresses a person works without it. The consumers of these events (`MarkNotification*Command`, the outbox registrations in `NotificationsInfrastructureExtensions.cs`) are read one by one, as slice (c) of #7393 did.
- **(d) The handler and the repository.** `RequestNotificationCommand.TenantId` becomes `TenantId?`; the two duplicate guards compare with a null-safe tenant; the studio defaults are skipped when the tenant is null (the platform defaults apply, as they already do for a person with no tenant default). **Invariant: a null tenant is legal only with an `actor:` recipient.** A `client:` ref is a CRM row of a studio and has no meaning without one; `Create` refuses the pair with a typed error. The studio-scoped readers (`GetPendingAsync`, `GetInWindowAsync`, `GetUnreadAsync`, `MarkAllRead`, the admin list) keep a non-null tenant and so **never return** a studio-less row — it is the recipient's, read by recipient (`GetByRecipientRefsAsync` already exists), not the studio's.
- **(e) The two producers for a studio-less class.** The adapter and the sweeper take `TenantId?`, and for a null tenant resolve the people from the occurrence's own parts and from the venue-less bookings of the slot, not from a studio roster. The sender is the teacher (D42-W3), see §4. Delivery is the studio's own dispatcher with the owner's channel rule (§6, item 5): in-app always, push by urgency and settings, e-mail only if the person turned it on.
- **(f) The flag.** `Release.Attendance.StudioLessOccurrence` is switched on only after (a)–(e) and after the full cycle (opened → closed → reflection → both emails) is checked on staging with the real action (the owner's condition, DEC-364 item 7).

Each of (b)–(e) is its own issue and PR; (a) can go with (b).

## 4. The sender is the teacher (D42-W3)

D42-W3: a message is sent in the name of the space or of the teacher; FlowOS speaks only for security, documents and data. For a class with no studio the name is the teacher's. The owner answered both (§6, items 1 and 2): the name falls back from the display name to the profile's first and last name to «Ваш викладач» (*narrowed by the owner on 2026-10-18: there are no separate first/last-name fields yet, so the order is the teacher's `DisplayName` → «Ваш викладач», DEC-368 item 25*), and the address stays the platform's, the name reading «{Викладач} через FlowOS».

## 5. What a tenant protected, and what replaces it

A studio's notifications are read by the studio's admin screens and counted in its unread badge. A null-tenant row must not appear there, and it cannot, because those readers keep a non-null tenant (§3 d). What replaces the tenant as the isolation boundary is the **recipient**: the row is reachable by `actor:<id>` and by nobody else — the same rule that makes an `ActionItem` of a solo teacher visible only to them (DEC-361). A test per reader proves a studio-scoped read does not return it (with a tenanted control row, so an empty answer cannot pass for the right reason).

## 6. The owner's answers (team chat, 2026-10-17 23:20)

General principle: **a class with no studio behaves like a studio class, only the host is the teacher themself.** No rules of its own for this branch.

1. **Sender with no display name.** Order: the display name, then the first and last name from the profile, then «Ваш викладач» — **until separate name fields exist the middle step is empty**: `StudentProfile.DisplayName` / `PractitionerProfile.DisplayName` are used, and the order is the teacher's `DisplayName` → «Ваш викладач» (owner, 2026-10-18, DEC-368 item 25). An empty name, or an e-mail address in place of a name, does not occur. A test for all three cases.
2. **`From`.** The address is the platform's (`no-reply@…`); the name is «{Викладач} через FlowOS», as D42-K-E2 does for a space. No separate sending identity.
3. **Reminders with no host.** Yes: to the teacher at +2 h and at +24 h after the end, as to the host in a studio. Both fall inside the 48 h reflection window (D20-T2). If the mark is already set, the reminder is not sent.
4. **The closed-class email.** The same recipients as in a studio: the teacher and the students by the same presence rule. No exceptions.
5. **Channels — not «email only».** The same dispatcher as for a studio (D22-R1…R3, D42-C1): **in-app** («Потребує дії» / «Вхідні») always; **push** by the urgency class and the person's settings; **e-mail only if the person turned it on** — the reminder and the closed-class email are not mandatory (D42-K-C2). **As built and as the owner accepted it (2026-10-18, DEC-368 item 10): these e-mails are opt-out, on by default, as a studio's are** — a deviation of the code from D42-K-C2 for *every* key, not only these, corrected by #7622 and not in this chain; in-app is decided by the dispatcher (D22), and condition (c) of the flag counts as met with a link to that task.

**Accepted:** the invariant «a null tenant is legal only with an `actor:` recipient» — it needs a test. The unique indexes are rebuilt `NULLS NOT DISTINCT` (D24-Q15).

**Order:** this note is reviewed by someone other than its author, then merged; slices (b)–(e) follow the note; the flag is switched on last, by DEC-364 item 7.

## 7. What I did not measure

- How each of the four dispatch workers (`EmailNotificationDispatchWorker`, `TelegramNotificationDispatchWorker`, `MessengerNotificationDispatchWorker`, `DigestDispatchWorker`) uses the tenant: counts only (5, 7, 10, 5 occurrences of `TenantId`), not read. The email worker reads a CLIENT's address by tenant (`:243`) — a path a studio-less row never takes, because of the actor-only invariant, but the other three were not opened.
- How the template renderer gets the studio name, and so what the text of these two emails says today when there is no studio.
- The 39 outside users of `RequestNotificationCommand` / `NotificationRequest`: counted, not each read; the number of those that pass a tenant they cannot have is not known.
- How the venue-less students of a slot are listed: `IBookingAdminClient.GetSlotBookingsAsync` takes a tenant (`ClassClosedNotificationAdapter.cs:122`); the read for a venue-less slot (`CreateVenuelessBookingCommand`'s bookings) was not opened.
- The cost in lines. §3 is an order of work, not an estimate.
