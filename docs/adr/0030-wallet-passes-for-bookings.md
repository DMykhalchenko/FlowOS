# ADR-0030: Wallet Passes for Bookings — Build Google Wallet First, Then Apple Wallet; One Platform Issuer Per Platform; The Pass Is a Best-Effort Surface, the Reminder Stays the Notification

Trace ID: TRC-ADR-0030
Status: Proposed (research of #7232, for owner ratification). The owner confirmed the order, Google first, on 2026-12-18; open questions 2–4 are still open. The shared layer (#10876) is being built.
Related: D26-W1…W3, D26-K6…K12 (`docs/ui/redesign/decisions-D26-before-class.md`), DEC-274, DEC-275, #7230 (notification channels), #7427 (`SlotLeaderReplaced`), #6210 (guest booking), `docs/operations/wallet-passes-research-2026-11.md`, `docs/domain/events.md`, `docs/architecture/domain-event-outbox.md`

## Context

The owner asked (2026-10-10) for an electronic pass for Apple Wallet and Google Wallet after a booking, with a reminder on the lock screen about an hour before the class, tied to the studio's address. D26 settled how it looks and when it updates (D26-W1…W3, K6…K12): both wallets, no QR, updates by itself on a change of time, place or leader, «скасовано» on a cancellation, a one-time link for a guest, the studio's or the teacher's name and logo. D26-K8 left the lock-screen reminder as a hypothesis to be checked.

The research ([`wallet-passes-research-2026-11.md`](../operations/wallet-passes-research-2026-11.md)) found: on neither platform is the lock-screen reminder a promise (Apple's relevance is passive, with no documented lead time and a radius it calls an implementation detail; Google's geo and day-of reminders follow Google's own rules). Google needs an issuer account and a review for publishing access, no per-device registry; Apple needs a certificate, a web service and APNs. Nothing was confirmed on a real device.

## Decision (proposed)

1. **Build, in two slices, Google Wallet first.** Google needs no device registry or push service of ours (an object update through the REST API), so it proves the pass, its content and its lifecycle at the lowest cost; Apple follows on the same `WalletPass` store with the web service and APNs. The order may be swapped by the owner without changing anything else here.
2. **The pass is a best-effort surface, not the reminder.** The reminder stays the notification of #7230 (`booking.reminder.upcoming`, the actor's threshold `PlatformCountdownPreference`, D26-K12). Product copy never promises a lock-screen time because of the pass. What the pass promises is **correctness**: the time, place and leader on it follow the class, and a cancelled booking says so.
3. **One platform issuer per platform** (one Apple Pass Type ID and certificate, one Google issuer and service-account key), the studio's name and logo drawn **per pass** (D26-K11). A studio-owned issuer would need every studio to hold an Apple Developer team or a Google issuer — rejected. Certificate and key live in the ops secret store (sops), never in the repository; the signing key is kept off the web process where Apple advises it; rotation is written before the first pass.
4. **Pass content for privacy:** on the lock screen only the studio's name, the time and the place — never the client's name, the price or the payment status; «що взяти з собою» is on the back only (D26-K7). Apple's update web service stores a device library identifier and a push token in the platform `WalletPass {bookingRef, serial, authToken, devices}` store (D26-K9), not in a tenant table; removing a booking removes them.
5. **Triggers are outbox consumers** (`IOutboxEventHandler`, D26-K10) registered together with the Wallet code: `ScheduleUpdated`, `SlotLeaderReplaced` (DEC-275), `BookingCancelled`, and the payment status the pass shows. No consumer exists today.
6. **No venue → no geo.** An event without a venue or an online class has no `locations`; its pass keeps the date (and says it is online). A guest gets a one-time link (token, expiry) and no promise of updates on Apple (D26-K9).
7. **Do not generate the `.pkpass` through a dependency by default.** The format is fully documented (manifest of SHA-1 hashes, a detached PKCS #7 signature with the WWDR certificate, through `System.Security.Cryptography.Pkcs`); a library (PassKitHelper, `dotnet-passbook`) is judged in the Apple slice against that, not adopted on this note's evidence.

**Built (#10876, store):** `notifications.wallet_passes` and `wallet_pass_devices`, one pass per booking, `IPlatformGlobal`: a teacher-owned class has no studio and a guest has no account, so the booking reference is the only owner a pass has. No booking is deleted today; `RemoveForBookingAsync` is there for when one is.

**Built (#10876, content):** `WalletPassContentBuilder` (Web) prints the organiser's name and image (D26-K11), title, time, place, leader and «що взяти» (back only); no client name, price or payment status. A **confidential class has no pass** (owner, 2026-12-18): a lock screen is read on a shared device.

**Built (#10876, changes):** three outbox consumers mark a pass changed: `BookingCancelled`, `ScheduleUpdated` and `SlotInstructorAssigned` (which covers a leader replacement). The pass shows no payment status, so no payment event is consumed. A change of «що взяти» alone raises no event and marks nothing.

## Consequences

- The first measurable result is **a pass on the owner's phones**, because the lock-screen behaviour can only be judged on a device (Apple says the Simulator does not support relevance or push). That is the first task of each slice, before anything is promised to users.
- A new platform store, an HTTPS web service (Apple), an APNs sender, two secrets and their rotation, and the owner's accounts (an Apple Developer team, a Google issuer in the legal entity's name) — none of which exist yet.
- The notification channel of #7230 is unaffected and remains the guaranteed reminder.

## Open questions for the owner

1. **Which platform first**, if not Google. And the accounts: the legal entity's Apple Developer team and Google issuer have to exist before any code.
2. **Pro-gating:** is a Wallet pass available to every studio and teacher, or a Pro capability like other studio integrations?
3. **May a studio switch passes off** (a per-studio setting), or are passes always offered next to «У календар»?
4. **Is a best-effort pass worth the two-slice cost** without the reminder promise — or is the product reason only the lock-screen reminder, in which case the answer is «defer»? This ADR recommends building because the pass also carries the up-to-date time, place and leader, which the notification alone does not keep in the person's pocket; that is a product judgement.

## Alternatives considered

- **Only one platform, permanently.** Rejected as a default: D26-K6 shows the button by platform (iOS Apple, Android Google, desktop both), and a one-platform product leaves half the users with a dead button.
- **A pass per studio issuer.** Rejected (see 3).
- **Defer all of it** until the reminder can be promised. Possible, see open question 4; nothing in the research says the promise will ever become possible.
- **Promise «an hour before» in copy.** Rejected: the platforms do not guarantee it.
