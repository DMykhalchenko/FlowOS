# Ubiquitous Language

Trace ID: TRC-UBIQUITOUS-LANGUAGE-001


Purpose: define shared terminology for FlowOS and avoid semantic drift between modules.

## Interface Vocabulary (Ukrainian UI layer)

The **domain** names are English and do not change (`Studio`, `Hall`, `Tenant`, `Instructor`, `Conductor`, routes like `/s/{slug}`). This section fixes the **Ukrainian words the UI shows a user**, so a space that is not a yoga studio — a room, a single facilitator, a rented hall — is not mis-named (epic #6941, owner 2026-10-04, #6943, as amended 2026-10-06/#7052 — see the supersession note below). The split is deliberate: the aggregate stays `Studio`; the label a practitioner reads is «Простір».

| Domain concept (unchanged) | Old UI word | New UI word | Notes |
|---|---|---|---|
| `Studio` (a tenant's business/space) | Студія | **Простір** | heading «Студія: {name}» → «Простір: {name}». The tenant/aggregate and `/s/{slug}` are untouched. |
| `Hall` / venue (a room inside a space) | Зал | **Приміщення** | #7052 (owner 2026-10-06) supersedes #6943's «Кімната». Match the word to replace only at a **word boundary** — never as a substring, or it corrupts «за**л**ишити», «за**л**ежить», «**зал**ежно». |
| `Instructor` (person running a class, in UI) | Інструктор | **Викладач** | #7052 (owner 2026-10-06) supersedes #6943's «Ведучий». A teacher-first term for whoever leads; domain `Instructor`/`Conductor` are unchanged. |
| `StudioInstructor` without `LinkedActorId` (a leader with no account) | — | **Інструктор** | D21-N1 (DEC-254, owner 2026-10-13): a leader **without** an account; **«Викладач»** above means a leader **with** an account. The wizard row is «Веде», not «Викладач». The words are not mixed in the UI. |
| feed cell «Простори» (available venues) | Простори | **«Вільні» sub-view of «Розклад»** | #6943 had named this «Вільні кімнати»; **#6295** (owner 2026-09-26) folded it into the «Вільні» sub-view of «Розкладу», which carries no room word — so «Вільні кімнати» no longer exists as a label (see `docs/ui/pages/me/feed/spec.md`). |
| settings category «Простори» | Простори | **Приміщення** | #7052 supersedes #6943's «Кімнати». The host's room-management page `/practitioner/venues` (the settings category `rooms` left in #10622). |
| settings category «Інструктори» (facilitators) | Інструктори | **Викладачі** | #7052 supersedes #6943's «Ведучі». Told apart from the «Викладач» owner-boundary section by its nesting under «Простір: {name}» (`docs/ui/pages/settings/spec.md` → Vocabulary; `?active=facilitators` id unchanged). |
| settings categories of «Простір» (D23-T2, DEC-256, owner 2026-10-13) | Викладачі · Приміщення · Профіль простору + Сторінки · Біллінг · Сповіщення студії | **Ведучі** · **Зали й оренда** · **Профіль і сторінка** · **Тариф і рахунки** · **Сповіщення учням** | DEC-256 supersedes #7052 for these category names (the order of the groups is unchanged). «Ведучі» lists teachers (with an account) and instructors (without, DEC-254). A student's «Підписки» is **«Обране»** (DEC-242). |

**Gender of «Викладач/Викладачка» (decision #7052, superseding #6943's «Ведучий/Ведуча»).** The **default, generic role term is masculine «Викладач»** (plural «Викладачі»), matching standard Ukrainian role-noun convention and the masculine default the replaced «Інструктор» already carried. Use the feminine «Викладачка» **only** where the UI refers to one specifically-identified woman in the singular (e.g. a named person's own profile where her gender is known from her account). Generic labels, list headers, filters, counts and role chips stay masculine «Викладач»/«Викладачі». Where a singular string cannot know the person's gender, keep «Викладач» rather than inventing a slashed «Викладач/-ка» form. (The same rule governed «Ведучий/Ведуча» under #6943; only the stem changes.)

## Platform
- Meaning: the FlowOS product as a whole (software, operational policies, billing model).
- Context: Platform / Tenancy.
- Related terms: Tenant, Platform Billing, Identity & Access.
- Must not be confused with: Studio (customer business).
- Example: "Platform applies feature flags per tenant plan."

## Tenant
- Meaning: logical business account boundary in shared infrastructure.
- Context: Platform / Tenancy.
- Related terms: Studio, TenantId, Tenant Settings.
- Must not be confused with: User, Client.
- Example: "All tenant-owned records are scoped by TenantId."

## Account
- Meaning: the single FlowOSUser identity (keyed by its Identity GUID, exposed as PlatformActorId) that a person owns across all tenants and role facets.
- Context: Platform / Identity.
- Related terms: PlatformActorId, User, Privacy Request.
- Must not be confused with: Client (a studio's CRM record of that person) or Tenant (a studio the person may own/work at). "Delete my account" means deleting this one platform identity, not a per-tenant record.
- Example: "The user requested deletion of their account, not just their membership at one studio."

## Review Account
- Meaning: an Account a platform admin created for an external reviewer (Meta App Review) who has no phone number to give the door. It signs in by email + password, is exempt from the phone gate only until its expiry (30 days), and its studio is withheld from every public surface (DEC-401).
- Context: Platform / Identity.
- Related terms: Account, PlatformActorId.
- Must not be confused with: a new kind of account key (the key is still the phone, DEC-116; this is a time-limited, revocable exception) or a test/seed account (nothing is seeded on production).
- Example: "The reviewer signed in with the review account; once it expired the phone gate held it again."

## Privacy Request
- Meaning: a tracked, auditable record that an authenticated user submitted an export or deletion request for their own account (#2144).
- Context: Platform / Privacy.
- Related terms: Account, PlatformActorId.
- Must not be confused with: CRM Client erasure (the existing `Client.Erase()`/`/admin/gdpr/erase/{clientId}` flow) — that is a host erasing one of their studio's customer records, tenant-scoped and admin-initiated; the opposite direction from a Privacy Request.
- Example: "The user's account-deletion Privacy Request is Requested until an operator fulfils it manually."

## Studio
- Meaning: yoga/wellness business operating inside one tenant.
- Context: Platform / Tenancy, CRM, Scheduling.
- Related terms: Tenant, Client, Instructor.
- Must not be confused with: Platform.
- Example: "Studio configures its schedule and pricing."

## User
- Meaning: authenticated identity (person/system account) with roles/permissions.
- Context: Identity & Access.
- Related terms: Role, Claims, Authentication.
- Must not be confused with: Client.
- Example: "User with Instructor role can mark attendance."

## Client
- Meaning: studio customer consuming services (classes, memberships, shop).
- Context: CRM, Booking, Memberships, Commerce.
- Related terms: Booking, Membership, Order.
- Must not be confused with: User (identity principal).
- Example: "Client booked evening yoga class."

## Lead
- Meaning: potential customer not yet fully converted to active client.
- Context: CRM.
- Related terms: Client, Source, Funnel Stage.
- Must not be confused with: Client.
- Example: "Lead converted to client after trial session."

## Instructor
- Meaning: role assignment linking a TeacherProfile (or a plain User) to a specific Tenant for the purpose of delivering classes. Tenant-scoped.
- Context: Scheduling, Attendance, Identity & Access.
- Related terms: TeacherProfile, Class, Attendance, User.
- Must not be confused with: TeacherProfile (portable identity), Receptionist.
- Example: "Instructor assignment active at Zen Studio for Maria K."

## TeacherProfile
- Meaning: portable professional identity for a movement teacher — independent of any specific studio. Carries bio, specialties, public slug, published class history, and brand asset references. Platform-scoped (no TenantId).
- Context: Teacher.
- Related terms: Instructor, StudioCollaboration, TeacherPublicPage.
- Must not be confused with: Instructor (tenant-scoped role assignment), User (auth identity).
- Example: "TeacherProfile for Maria Kovalenko with 247 clients and 3 active studio collaborations."
- Architectural note: the only aggregate in FlowOS that does not implement ITenantOwned. See DEC-011 (only its InstructorAssignment part is DEC-031's).

## StudioCollaboration
- Meaning: working relationship between a TeacherProfile and a Tenant. Has lifecycle (Invited → Active → Paused → Ended) and schedule scope (days, times).
- Context: Teacher.
- Related terms: TeacherProfile, Tenant, Instructor.
- Must not be confused with: Instructor assignment (operational role inside a session).
- Example: "StudioCollaboration between Maria K. and Zen Studio is Active, Monday/Wednesday/Friday 08:00."

## InstructorInvitation
- Meaning: an invitation, by a phone number, of a person without an account to become the account behind an existing instructor placeholder (`StudioInstructor`). It travels as a link in an SMS, or as a link the host copies when the stand has no SMS key.
- Context: Practitioner.
- Related terms: StudioCollaboration, Instructor, StudioInstructor.
- Must not be confused with: the client invitation (CRM, turns a client into a student) or the teacher's personal invitation (Relationships) — three disjoint token spaces behind `/invite/{token}`.

## TeacherPublicPage
- Meaning: the teacher's own branded public booking page, hosted at their FlowOS slug. Independent of any studio's public website. Clients book directly with the teacher.
- Context: Teacher, Website / Public Experience.
- Related terms: TeacherProfile, Booking, TenantBranding.
- Must not be confused with: Studio's public website (which is tenant-branded and studio-scoped).
- Example: "mariakovalenko.flowos.app — TeacherPublicPage with live classes and booking."

## TenantBranding
- Meaning: tenant's visual identity configuration — primary colour, accent colour, logo variants, favicon. Subject to WCAG AA contrast validation before activation.
- Context: Platform / Tenancy.
- Related terms: Tenant, TenantSettings.
- Must not be confused with: TenantSettings (operational config) or TeacherProfile branding.
- Invariant: primary colour must pass WCAG AA contrast against white and near-black before activation.
- Example: "TenantBranding activated with primary #2d6a4f after passing contrast check."

## RewardBalance
- Meaning: accumulated points total on a client's account within a tenant. Derived from granted Rewards; consumed for redemptions.
- Context: Gamification, CRM.
- Related terms: Reward, Achievement, Client.
- Must not be confused with: Reward (individual grant event) or Visit Package (visit credits).
- Example: "Client has RewardBalance of 240 points; 10 points redeemed."

## Receptionist
- Meaning: staff role managing front-desk operations.
- Context: CRM, Booking, Payments.
- Related terms: User, Booking, Client.
- Must not be confused with: Instructor.
- Example: "Receptionist created walk-in booking."

## Walk-in booking («Прийшла без запису»)
- Meaning: a confirmed booking the conductor makes, at or after the start of a class, for a person who came without one — in the same action as the presence mark and, when asked, the money taken on the spot (DEC-211 item 6, #7328). It states `Source = WalkIn` on the booking and on `BookingCreated`.
- Context: Booking (the booking), Attendance (the presence mark), Payments (the cash), composed in Web.
- Related terms: Booking, Presence mark, `CommitKind.WalkIn`.
- Must not be confused with: `CommitKind.WalkIn`, which is a property of a presence PART (how presence was committed, and what keeps its trust edges dormant until the person confirms) — a walk-in booking has both. Nor with the phone door's walk-in (#6362), which is a part with no booking and keeps paying by its part.
- Example: "The conductor admitted Olena as a walk-in: one booking, one present mark, 250 ₴ cash on the booking's order."

## Class
- Meaning: concrete class session intent (what happens in a scheduled session).
- Context: Scheduling, Booking.
- Related terms: Class Type, Schedule Slot.
- Must not be confused with: Class Type (template), Schedule Slot (time allocation).
- Example: "Class 'Morning Flow' is open for booking."

## Class Type
- Meaning: reusable definition/category of class (e.g., Vinyasa, Pilates).
- Context: Scheduling.
- Related terms: Class, Duration, Capacity Defaults.
- Must not be confused with: Class (instance delivered at time).
- Example: "Class Type Vinyasa defaults to 60 minutes."

## Schedule
- Meaning: planning structure containing class slots for a studio.
- Context: Scheduling.
- Related terms: Schedule Slot, Class.
- Must not be confused with: single Schedule Slot.
- Example: "Weekly schedule published for next month."

## Studio Schedule
- Meaning: every booking-open Schedule Slot across all of a practitioner's active studio collaborations, regardless of instructor — a coordination/visibility view, not "my own classes."
- Context: Scheduling, Practitioner (`/practitioner/schedule`).
- Related terms: Schedule Slot, StudioCollaboration; strict superset of the practitioner's own taught commitments (`/calendar`) and unclaimed-only slots (Стрічка «Простори», #2322).
- Must not be confused with: the practitioner's own commitments (instructor-filtered) or an unclaimed slot (instructor-absent) — Studio Schedule has no instructor filter at all.
- Example: "Studio Schedule shows every open class at the two studios I collaborate with, taught by anyone."

## Schedule Slot
- Meaning: specific time-bound slot assigned to a class/instructor.
- Context: Scheduling, Booking.
- Related terms: Class, Instructor, Capacity.
- Must not be confused with: Class Type.
- Example: "Slot Tuesday 18:00 has capacity 20."

## Slot Owner
- Meaning: WHO owns a Schedule Slot and therefore takes its payment — `Studio(tenantId)` or `Practitioner(actorId)` (DEC-094 rule 1). The entitlement gate reads the owner's subscription, not the venue's (rule 7).
- Context: Scheduling, Payments, Platform entitlements.
- Related terms: Slot Organiser, Venue (TenantId/Hall), SubscriptionSubject.
- Must not be confused with: the **venue** (`TenantId`/`Hall`, WHERE a class happens — under hoteling the two differ) or the **Instructor** (who conducts it).
- Example: "A class in a rented hall is owned by the practitioner; the studio is only the venue."

## Slot Organiser
- Meaning: WHO organises a class, as the teacher chose it in the wizard (DEC-249 item 6): `Self` (особисто), `OwnSpace` (мій простір) or `HostStudio` (a studio where the teacher teaches, «за запитом»). It is authoritative — it decides the Slot Owner, the payment recipient and whose Pro limits apply (D21-O2). «Веде» (the leader) and the venue are separate facts.
- Context: Scheduling (`SlotOrganizer`), Practitioner (the `allowed` choices come from active `StudioCollaboration`).
- Related terms: Slot Owner (the organiser resolves to it), StudioCollaboration, SlotHostingRequest (the `HostStudio` confirmation lifecycle, DEC-249 D21-K1).
- Must not be confused with: Slot Owner (the organiser is the richer intent; `OwnSpace` and `HostStudio` resolve to the same `Studio` owner) or the Instructor/leader «Веде» (DEC-254 — an instructor without an account is never an organiser).
- Example: "«Особисто» organiser → the class is owned by the practitioner, even in a studio's rented hall."
## Discount Coupon
- Definition: a percent off the client's next paid single class in one studio, given by a reward rule of kind Discount; applies by itself, once, within 90 days (DEC-455).
- Context: Payments.
- Related terms: Reward Rule, Order.
- Must not be confused with: a discounted trial (a studio's trial price) or a free class (a membership of one visit).

## Payment Terms
- Meaning: a slot-level pair (DEC-250) — the payment **Timing** (`Prepay | OnSite`) and the **Trial offer** (`None | Free | Percent(n)`, n ∈ 1..99; trial price = slot price × (1 − n%)). Set in the wizard, locked after the first booking.
- Context: Scheduling (`PaymentTerms` on `ScheduleSlot`); read by Booking/Payments to charge (#7424).
- Related terms: `PaymentTimingPolicy` (the studio-wide timing authority for a venue slot), `TenantTrialPolicy` (a studio's absolute trial price, kept separately).
- Must not be confused with: the studio's `PaymentTimingPolicy` — a venue-less class carries its own Timing, but for a studio class the studio policy wins and the slot's Timing is an unread default (DEC-250 K3). The Trial offer is always the slot's.
- Example: "«Особисто» class: Prepay, first lesson −50% → PaymentTerms(Prepay, Percent 50)."

## Individual Session
- Meaning: a one-to-one session — a Schedule Slot of type `Individual`, with exactly one seat (INV-SCH-006).
  It is either **open** (nobody named: listed and bookable like any slot) or **by invitation** (the host
  named the person it is for: absent from every public listing, feed and announcement, INV-SCH-007).
- Context: Scheduling, Booking, Relationships (a student's session proposal may ask for one).
- Related terms: Schedule Slot, Booking, Session-interest request.
- Must not be confused with: a group Class that happens to have capacity 1 (still a public class), or a
  Session-interest request (a signal — no slot exists yet).
- Example: "Олена created an individual session for Марія on Thursday 18:00, by invitation."

## Class Format
- Meaning: whether a class is held `InPerson` or `Online`. Fixed at creation (INV-SCH-011); orthogonal to the event type, so an Individual or Series class can be online.
- Context: Scheduling.
- Related terms: Online Class, Meeting Link, Schedule Slot.
- Must not be confused with: Event Type (Class / Masterclass / Series / Individual — presentation and recurrence, not venue).

## Online Class
- Meaning: a Schedule Slot with `Format = Online` — it has a Meeting Link and no hall, address or GPS point. A studio's online class keeps its `TenantId`; an independent practitioner's has none.
- Context: Scheduling, Booking.
- Related terms: Class Format, Meeting Link, Join Window.
- Must not be confused with: a **venue-less** slot — in DEC-107/DEC-109 that means a tenant-less street/outdoor/pop-up slot with a physical place and no studio. An online class has no physical place at all. (The word "Online" in the iCal/Google location fallback means "no hall and no address" and predates this term; it does not mark an online class.)
- Example: "Олена runs a Pro online class on Thursday 18:00; Марія, who booked it, sees the link from 17:30."

## Meeting Link
- Meaning: the https URL of an online class's external video room (Zoom, Meet, Jitsi…), a value object. Shown only to confirmed participants and the class's host staff; never in a public page, feed, calendar, announcement, event or log.
- Context: Scheduling.
- Related terms: Online Class, Join Window.

## Join Window
- Meaning: the interval in which a confirmed participant may be shown the Meeting Link — from 30 minutes before the start until 2 hours after the end of the class.
- Context: Scheduling (the rule), Booking (who is confirmed).
- Related terms: Meeting Link, Online Class.

## Collaboration Recommendation
- Meaning: a suggestion from a student (the **Recommender**) that a studio and a practitioner collaborate, in
  either direction (studio → practitioner, practitioner → studio). It reaches the recipient as a notification
  and expires after 7 days unless dismissed, superseded or acted on. The recommender's name is shown (owner
  decision) and detached on account deletion.
- Context: Relationships.
- Related terms: Recommender, Studio Collaboration, Follow.
- Must not be confused with: an endorsement (Poruka — a trust signal; a recommendation is never one,
  INV-REL-013), a Session-interest request (a student asks one practitioner for a session), or a Studio
  Collaboration (the agreed relationship — a recommendation never creates one).
- Example: "Марія, яка стежить і за студією, і за Оленою, порадила їм співпрацю."

## Recommender
- Meaning: the student who makes a Collaboration Recommendation; must follow both the studio and the practitioner.
- Context: Relationships.
- Related terms: Collaboration Recommendation, Follow.
- Must not be confused with: an endorser (Poruka) or the recipient of the recommendation.
- Example: "The Recommender's block is per direction: dismissing one never silences another recommender."

## Booking
- Meaning: reservation by client for a specific schedule slot.
- Context: Booking.
- Related terms: Client, Schedule Slot, Attendance.
- Must not be confused with: Attendance (actual presence).
- Example: "Booking confirmed for Client C-102."

## Attendance
- Meaning: actual participation record for booked or admitted client.
- Context: Attendance.
- Related terms: Booking, Instructor, Reward.
- Must not be confused with: Booking.
- Example: "Attendance marked as Present."

## Conductor
- Meaning: the person who runs a class — its teacher as it stood when the class began, when that teacher has a platform account; otherwise any Host of the studio. Only the conductor marks the roster, adds or removes walk-ins, rules on presence and closes the class (DEC-147, proposed).
- Context: Attendance.
- Related terms: Instructor, Attendance, Host.
- Must not be confused with: Host (the studio's account, which conducts only when the class has no teacher with a platform account), or the slot's current Instructor (which may be changed later without moving conduct).
- Example: "The teacher is the class's conductor, so the host sees the roster but cannot close it."

## Membership
- Meaning: entitlement product governing access/usage over time or visits.
- Context: Memberships.
- Related terms: Membership Type, Visit Package, Payment.
- Must not be confused with: Payment.
- Example: "Membership allows 8 visits per month."

## Membership Type
- Meaning: template defining membership rules (duration, limits, freeze policy).
- Context: Memberships.
- Related terms: Membership, Visit Package.
- Must not be confused with: active Membership instance.
- Example: "Membership Type 'Unlimited Monthly'."

## Visit Package
- Meaning: bundle of prepaid visits/credits usable for class access.
- Context: Memberships.
- Related terms: Membership, Booking.
- Must not be confused with: Payment transaction.
- Example: "Visit Package with 10 visits purchased."

## Payment
- Meaning: financial transaction state and lifecycle event. Under DEC-072 a Payment is one **Settlement**
  row against an **Order**, not the order itself.
- Context: Payments.
- Related terms: Order, Settlement, Invoice, Membership.
- Must not be confused with: Membership entitlement, or the Order it settles.
- Example: "Payment status changed to Succeeded."

## Order
- Meaning: what is owed for one thing — the amount due, the client it is owed by, and the list of
  **subject references** naming what it is owed for. It has its own identity and outlives the booking it
  started with, so rescheduling appends a new subject rather than minting a new order (DEC-072, ADR-0017).
- Context: Payments.
- Related terms: Settlement, Payment, Subject Reference.
- Must not be confused with: a Payment (one settlement against the order) or the provider-facing order
  identifier a callback matches on, which belongs to a single settlement attempt and stays unique.
- Example: "The order is settled: a cash receipt of 40000 kopecks against 40000 due."

## Settlement
- Meaning: one recorded line closing money against an Order — online charge, cash/desk receipt, comp,
  refund or write-off. Whether an order is paid is **derived** from the balance of its settlements and is
  never stored as a flag (DEC-072).
- Context: Payments.
- Related terms: Order, Payment.
- Must not be confused with: a settlement *marker on a booking* — no such field exists; DEC-072 supersedes
  the DEC-070/DEC-071 clauses that proposed one. A comp is a recorded line, not an absent one.
- Example: "Host added the student for free — a comp settlement of the full amount."

## Subject Reference
- Meaning: the opaque string by which an Order names what it is owed for (`"booking-<guid>"` today). It is
  the only link between a Booking and its money — there is no foreign key, by module-boundary design — and
  the list is append-only, so a reschedule points the order at the new booking without rewriting anything a
  payment provider has seen.
- Context: Payments.
- Related terms: Order, Booking.
- Must not be confused with: the provider-facing order identifier, which is a different field, unique per
  settlement attempt, and never rewritten.
- Example: "The order carries two subjects: the original booking and the one it was moved to."

## Invoice
- Meaning: billable financial document/record associated with chargeable action.
- Context: Payments, Commerce.
- Related terms: Payment, Order.
- Must not be confused with: Payment status event.
- Example: "Invoice generated for membership renewal."

## Stored Payment Method
- Meaning: an opaque, provider-tokenized authorization credential reference a student saves for reuse,
  displayed only as masked brand/last4/expiry. Design ratified in DEC-067; persistence not yet implemented
  (target — #2296).
- Context: Payments.
- Related terms: Payment, Provider Token, Payment Provider.
- Must not be confused with: Payment (a single transaction's lifecycle) or Membership (an entitlement). The
  system never custodies or transmits funds via a stored method itself (payment-patterns.md PRINCIPLE-001) —
  charging still goes through the ordinary Payment lifecycle.
- Example: "Student has 1 stored payment method (Visa •••• 4242)."

## Provider Token
- Meaning: the opaque string a payment provider (LiqPay/Monobank) returns after its own hosted card-tokenization
  flow. FlowOS never sees or stores raw PAN/CVV; the token is meaningless outside that provider's API.
- Context: Payments.
- Related terms: Stored Payment Method.
- Must not be confused with: any FlowOS-issued identifier — it is entirely provider-owned.
- Example: "ProviderToken persisted as an opaque string; never surfaced through any query or log."

## Payment Rail
- Meaning: whether a Payment Provider settles money from a payer who is **not** in the room (online) or from a
  card present at the studio's desk (in person) — `PaymentProviderRail.IsOnline`, an exhaustive switch so a new
  provider is classified deliberately. The Pro gate applies to the online rail only (DEC-093, #4337); in person
  is «Оплата в студії» in plastic and stays free (owner rulings 2026-08-23 and 2026-09-26, DEC-151).
- Context: Payments.
- Related terms: Payment Provider, Terminal, Pro entitlement.
- Must not be confused with: the issuing bank — monobank has an online provider AND an in-person one.
- Example: "Monobank and LiqPay are online; PrivatBank Terminal and monobank Terminal are in person."

## Terminal (Tap-to-Phone)
- Meaning: an in-person Payment Provider through which the payee — a studio at its desk, or a practitioner on
  their own phone — takes a card in a
  bank's own app — PrivatBank's «Термінал» (`PrivatBankTerminal`, #2870) or monobank's «Термінал by mono»
  (`MonobankTerminal`, Tap-to-Phone / T2P, #6359). Its settlements are `PosCharge*` transitions of a Payment.
- Context: Payments.
- Related terms: Payment Rail, Integrator Id, Payment.
- Must not be confused with: the online Monobank checkout — a separate provider with its own connection, even
  when the studio uses the same monobank merchant token for both (DEC-151).
- Example: "A monobank-only studio connects the monobank Terminal and takes cards without a Privat24 account."

## Integrator Id
- Meaning: monobank's identifier for **FlowOS** as a Tap-to-Phone integrator, issued by monobank support and
  sent in every T2P charge deeplink. Platform configuration (`MonobankTerminal:IntegratorId`), never tenant
  data; the monobank Terminal is offered to studios only while it is set (DEC-151).
- Context: Payments / Platform configuration.
- Related terms: Terminal (Tap-to-Phone).
- Must not be confused with: the studio's merchant token or terminal id (MT…), which are per-tenant credential.
- Example: "Without an integrator id no T2P deeplink can be built, so the settings tab hides the group."

## Notification
- Meaning: system-triggered communication intent/delivery artifact.
- Context: Notifications.
- Related terms: Reminder, Channel, Template.
- Must not be confused with: generic Message content managed by external platforms.
- Example: "NotificationRequested for class reminder T-24h."

## Reward
- Meaning: granted benefit to client (discount, bonus, credit, perk).
- Context: Gamification.
- Related terms: Achievement, Challenge.
- Must not be confused with: Achievement.
- Example: "Reward granted after 5 attended classes."

## Achievement
- Meaning: milestone recognition based on behavior/events.
- Context: Gamification.
- Related terms: Reward, Challenge, Streak.
- Must not be confused with: Reward (benefit payload).
- Example: "Achievement 'First Class' unlocked."

## Challenge
- Meaning: time-bound or rule-bound objective for engagement.
- Context: Gamification.
- Related terms: Achievement, Reward.
- Must not be confused with: one-time Achievement milestone.
- Example: "Challenge: 8 visits in 30 days."

## RewardRule
- Meaning: an owner's rule «за що → що» — when a trigger happens (a plan completed, N attendances; later a streak of N weeks) the subject is given points, a badge, a free class or a discount. Owned by a studio or by a teacher with no studio. A trust signal is never a trigger.
- Context: Gamification.
- Related terms: Reward, Achievement, BadgeSpec.
- Must not be confused with: Reward (a priced benefit a client redeems) or the code-only default rules (10 / 5 / 50 points) an owner has until they make their own for a trigger.
- Example: "The studio's rule: plan completed → badge «Лотос»."

## BadgeSpec
- Meaning: the data of a badge a rule gives — a name, an icon key, an optional description. Copied into the grant, so editing the rule never rewrites a badge already given.
- Context: Gamification.
- Related terms: RewardRule, Achievement.
- Must not be confused with: Achievement (a milestone of a closed set of types).
- Example: "BadgeSpec(«Лотос», achievement, «за перший план»)."

## Product
- Meaning: sellable item in mini shop catalog.
- Context: Commerce.
- Related terms: Order, Gift Certificate.
- Must not be confused with: Membership unless explicitly modeled as product class.
- Example: "Product Yoga Mat listed in catalog."

## Order
- Meaning: commerce transaction aggregate for purchased items.
- Context: Commerce.
- Related terms: OrderItem, Payment.
- Must not be confused with: Payment state machine.
- Example: "Order moved to Paid after payment confirmation."

## Gift Certificate
- Meaning: prepaid redeemable value instrument.
- Context: Commerce, Payments.
- Related terms: Product, Order, Internal Credits.
- Must not be confused with: Reward.
- Example: "Gift Certificate redeemed for class package."

## Integration
- Meaning: configured external system connection (provider + credentials + mapping rules).
- Context: Integrations.
- Related terms: Automation Workflow, Webhook.
- Must not be confused with: internal module contract.
- Example: "Integration with Meta webhooks enabled."

## Automation Workflow
- Meaning: orchestrated automation process (internal jobs or external n8n flow).
- Context: Automation.
- Related terms: Notification, Integration, Analytics.
- Must not be confused with: core transactional domain logic.
- Example: "Automation workflow sends re-engagement sequence."

## ContentPage
- Meaning: studio-authored content page with a publish lifecycle (Draft/Published/Archived).
- Context: Content Hub.
- Related terms: Slug, Body, Publish.
- Must not be confused with: Website `PublicPage` (the rendered projection) or `LandingSection` (marketing composition).
- Example: "Publish the 'studio-policies' ContentPage."

## Learning Path
- Meaning: studio-published ordered curriculum a student enrols in and progresses through.
- Ownership: decided to be owned by a studio OR a teacher (`PlanOwner`, DEC-146 (item 5 is DEC-154's)); today's code is studio-only until that lands.
- Context: Learning Paths.
- Related terms: Path Step, Enrolment, Step Progress.
- Must not be confused with: ContentPage (a single authored page) or Class Type (a session template).
- Example: "Beginner Foundations Learning Path has 6 steps."

## Enrolment
- Meaning: a student's enrolment into a Learning Path; tracks per-step progress to completion.
- Context: Learning Paths.
- Related terms: Learning Path, Step Progress, Client.
- Must not be confused with: Booking (a session reservation) or Membership (an entitlement product).
- Example: "Client enrolled in the Foundations path; 3 of 6 steps complete."

## Critical Distinctions
- ContentPage vs PublicPage: `ContentPage` is the owned authoring aggregate (Content Hub); `PublicPage` is the rendered projection (Website).
- Learning Path vs ContentPage: `Learning Path` is a sequenced curriculum (may reference ContentPages as lessons); `ContentPage` is a single authored page.
- Enrolment vs Booking: `Enrolment` is progress through a curriculum; `Booking` is a single session reservation.
- User vs Client: `User` is authenticated actor; `Client` is business customer profile.
- Tenant vs Studio: `Tenant` is isolation boundary; `Studio` is business operating within tenant.
- Class vs Class Type vs Schedule Slot: `Class Type` is template, `Class` is session intent, `Schedule Slot` is specific time allocation.
- Booking vs Attendance: `Booking` is reservation, `Attendance` is actual participation.
- Membership vs Payment: `Membership` is entitlement, `Payment` is financial settlement.
- Order vs Payment: `Order` is commerce aggregate, `Payment` is transaction lifecycle.
- Reward vs Achievement: `Achievement` is milestone; `Reward` is granted benefit.
- Notification vs Message: `Notification` is system intent/delivery model; `Message` is channel content artifact.
- Platform billing vs studio client payments: platform billing concerns Studio->Platform obligations; client payments concern Client->Studio purchases.

## Teacher–student invitation
A one-time link a teacher issues for one named person (`TeacherStudentInvitation`, `Relationships`, #6652). Accepting it records a teacher→student edge (DEC-123 point 2). Not the CRM `ClientInvitation` («Запросити як учня»), which links a studio's `Client` record and belongs to a tenant; this one is platform-owned by the teacher and creates no `Client`. The **invitee** is the person named on it before an account exists — not a `Client`. Its contact is a recognition label, never a credential.

## Contact request («запит контактів»)
A space or a teacher (the asker, «питач») asks a person who keeps their contact closed to open it (`ContactRequest`, `Relationships`, DEC-422, #11042). The person answers in «Потребує дії»: «Відкрити» switches the chosen channels on for every teacher and space (one switch, DEC-421), «Не зараз» blocks the same asker from asking the same person for 30 days. The asker sees only «запит надіслано», «запит відхилено» or the button again — never the reason, the answer time or the channels chosen. Not a disclosure (`ContactDisclosure` records a read of a contact) and not a notification.
