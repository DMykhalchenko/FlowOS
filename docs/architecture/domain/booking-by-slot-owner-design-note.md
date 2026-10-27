# Booking by the Owner of the Slot — Design Note for #7480 (DEC-276 items 2–4, an amendment of DEC-119)

Trace IDs: D27-G2, D27-K1, DEC-276, DEC-119
Status: **DESIGN NOTE.** Written on 2026-10-17 on the owner's instruction of that evening (§4 of the team-chat message): *«Не сейчас. Сначала заметка о дизайне, как A0: какие 8 мест, что меняется в DEC-119, кто что видит. Затем ревью другого агента и слово владельца. Код — после.»* The reviewer's pass (QA) is done and this note was amended for it. The four open questions of §9 are **decided by the owner on 2026-10-19** (see §9). Still gating code: the explicit owner word to begin §8's slices, and the open blocker #7474 for the cancel path only (slices b/c are not gated by it).
Author: Zenbook. **Reviewer: another agent, not the author.**

Method: every number and every `file:line` below was read from `main` on 2026-10-17 with `grep` (and, where said, by opening the file); a number marked *(lower bound)* is a regex count and the real one is not smaller. What I did not measure is said so in §7.

## 1. The question

DEC-276 items 2–4 say: a booking of a slot that a **practitioner owns** keeps the **tenant of the place** (the studio whose hall it sits in) and carries the **student's `PlatformActor` subject**; the studio's CRM does **not** get a `Client` for that student; a `StudentProfile` and a teacher → student edge are formed exactly as for a venue-less class.

The code cannot say that today, because DEC-119 made **subject and tenant one axis**.

## 2. What exists

- `Booking` is `INullableTenantOwned` (DEC-119). `Booking.cs:15` states the rule: *«Subject.Kind == PlatformActor iff TenantId is null»*, and that `Create()` and `CreateForVenuelessEvent()` are the only constructors, each enforcing its half.
- Two public getters are written so that **the ~90 tenant-scoped consumers need no change**: `Booking.TenantId` and `Booking.ClientId` **throw** for a booking whose subject is a `PlatformActor` (`booking.tenant_id_not_applicable_for_platform_subject`, and `Subject.AsClientId()`). The comment at `Booking.cs:21–25` is explicit that this holds *because none of those consumers can reach a venue-less booking*.
- Three creation paths in `src`: `Booking.Create` (`CreateBookingCommand.cs:91`, tenant + `Client`), `Booking.CreateForVenuelessEvent` (`CreateVenuelessBookingCommand.cs:49`, actor, no tenant), `Booking.CreateForWalkIn` (`CreateWalkInBookingCommand.cs:56`, #7328).
- **The route is chosen by one fact: `slot.TenantId` is null or not.** `VenuelessBookingClient.cs:47` and `VenuelessBookingEndpoints.cs:49` *refuse* a slot that has a tenant with `booking.not_a_venueless_slot`; every other path resolves a host `Client` for the slot's tenant.
- Result for a rented slot today: its `TenantId` is the studio's (B-5 sets the venue, the owner stays the person), so it goes down the **tenant path** and the student becomes a `Client` of the studio — the thing DEC-276 forbids. The venue-less path refuses it.

## 3. The proposal

**Two axes, as `ScheduleSlot` already has them (`Owner` and `TenantId` are independent, DEC-109).** The decision "whose booking is it" is taken from the **owner of the slot**, not from whether it has a tenant:

| Slot owner | Slot tenant | Subject of the booking | Host `Client` | Today |
|---|---|---|---|---|
| Studio | studio | `Client` (CRM) | created, as now | works |
| Practitioner | none | `PlatformActor` | none | works (venue-less) |
| Practitioner | studio (a leased hall) | **`PlatformActor`** | **none** | **cannot be booked** (tenant path would mint a studio `Client`; venue-less path refuses it) |

Changes to the model, in the smallest form I can see:

1. **The coherence rule becomes an implication, not an equivalence.** Was: `Subject.Kind == PlatformActor ⟺ TenantId is null`. Becomes: `TenantId is null ⇒ Subject.Kind == PlatformActor` (unchanged, still guarded) and `Subject.Kind == Client ⇒ TenantId is not null` (unchanged); a **third combination is allowed: `PlatformActor` subject with a tenant**, and only for a slot whose owner is a practitioner. The aggregate cannot see the slot, so — as `CreateForVenuelessEvent` already does — **the caller states the owner kind** and a test pins it.
2. **One factory for an actor's booking** with an optional tenant (the venue-less factory generalised, not a fourth path). Name and signature are for the review; `CreateForVenuelessEvent` is a name that stops being true.
3. **One Web selector** "whose booking is it" (input: the slot; output: `Client` route with its tenant, or `Actor` route with the tenant-of-place or none). It replaces the per-call-point condition below. `booking.not_a_venueless_slot` disappears with it: the rule is by owner, so no slot is "the wrong kind".
4. **The payment goes to the slot owner as before.** The widget's payment path asks for the connections of `slot.Owner.ToSubject()` (`WidgetBookingClient.cs:363`), not of the booking's subject; the other payment paths were not read — to be confirmed in the review, see §7.

## 4. The call points (measured)

Places that decide the route or mint a host `Client` for a booking, in `src/Web` (the list in the issue had eight names; **four of them contain no condition at all** — they call `slot.TenantId` directly — so the real question per place is "which `Client` does it make", and the census is by that):

| # | Place | Line(s) | What it does now | What changes |
|---|---|---|---|---|
| 1 | `PublicBookingEndpoints` | `:155` | resolves a linked host `Client` for the slot tenant | route by owner |
| 2 | `PublicBookingGuestRegisterEndpoints` | `:175` | same, for a guest who registers | route by owner; **a guest on a teacher's slot must get an account** (issue DoD) |
| 3 | `WidgetBookingClient` — linked | `:256` | linked host `Client` | route by owner |
| 4 | `WidgetBookingClient` — unlinked | `:275` | **unlinked** host `Client` from a phone proof | route by owner; an unlinked guest has no actor — the same account rule as #2 |
| 5 | `RescheduleClient` | `:195`, `:224`, `:350` (conditions), `:199` (resolve) | requires `detail.TenantId`, resolves a host `Client` for the new slot | route by owner for the new slot |
| 6 | `EventDetailClient` | `:313` (venue-less branch), `:741` (resolve) | already has a venue-less branch keyed on `TenantId is null` | the branch is re-keyed on owner |
| 7 | `TelegramBookingAdapter` | `:257` | linked host `Client` | route by owner |
| 8 | `ConductorPhoneAddClient` | `:142`, `:288` (conditions), `:209` (resolve) | the conductor adds a person by phone; resolves a host `Client` | route by owner; the walk-in path (#7328, `WalkInAdmissionClient`) must be read for the same fact |
| 9 | `BookingAdminClient` | `:322` (`slot.TenantId is not null` refuses), `:298–308` (eligibility) | the cancel of a venue-less booking is allowed only for a slot with no tenant | cancel by owner, not by tenant |
| 10 | `WalkInAdmissionClient` (#7328) | `:91` (requires the slot's tenant), `:122–131` (takes or creates a studio `Client`, then creates the booking with it) | a walk-in at a rented class would mint a studio `Client` for the person — the conductor there is the practitioner. *Added after the review of QA (the author of this code); read, not guessed.* | route by owner; the presence mark and the payment that follow (`:148–169`) are keyed on that `Client` and must follow the actor |
| 11 | `VenuelessBookingClient` / `VenuelessBookingEndpoints` | `:47` / `:49` | refuse a slot with a tenant | removed with the selector |
| **new** | `MembershipPurchaseClient` | `:187` | resolves a host `Client` to sell a membership | **not in the issue's list.** A membership is a studio's product, so a purchase may stay `Client`-scoped; whether a practitioner's rented class can be paid by a membership is a question for the owner (§9, Q3) |

So the issue's eight become **ten places that must change (#1–#9 and the walk-in #10), one that must be deleted (#11), and one that must be asked about (the membership purchase)**.

## 5. Who sees what (the readers)

The issue asks that the tenant-scoped readers *see such a booking and give the host no name*. The rule I propose: **the studio sees a number in the day of the hall; the practitioner sees the people; nobody reads a studio CRM that was never written.**

| Reader | Today | After |
|---|---|---|
| `GetBySlotAsync` (Booking) | by (tenant, slot) | must return a `PlatformActor` booking that has the tenant of the place; no name resolution against the studio CRM |
| the class roster (`GetClassRosterQuery`, #7800/#7801) | already branches on subject kind | the studio host who does **not** lead gets the count only (hall owner role — **slice 3 of #7674, not built**), the leader gets names |
| `ParticipantReminderSweeper` | reads `booking.ClientId` | must read the actor for this booking |
| `TrustReflectionClient` | tenant path | must find the booking by actor |
| `SendToBookedClient` (#7451) | branches on subject kind | to be checked: the studio must not be offered the people of a rented class |
| `PersonalDataActorResolver` / `PersonalDataEraser` | branch on subject kind | the erasure of a person must reach a tenant-scoped `PlatformActor` booking |
| `PersonalDataProjectionBackfillJob` | splits tenant-scoped vs not | same |
| `WalkInPaymentClient.ConfirmedBookingIdForAsync` + `WalkInBookingMatch` (#7908) | keep only `SubjectKind == Client` bookings (`WalkInPaymentClient.cs:453`) and key the match by CRM client (`WalkInBookingMatch.cs:5`) | *Added after the review of QA.* A rented-class booking by an actor would match no walk-in and the person would pay by their part — the double-order shape #7908 closed for client bookings. The match must learn the actor subject |

## 6. What changes in DEC-119

DEC-119 (decided, owner ruling 2026-09-05) is already marked *superseded in part by DEC-276* for the axis rule. What is left to amend **in the same change** as the code (the issue says so):

- Its title and item on *«a nullable-tenant `BookingSubject`»* stay true; the **coherence sentence** (`Booking.cs:15`) and its mirror in the decision text change from "iff" to the two implications above.
- "Booking confirmation alone — not attendance — authorizes the no-studio `ClientBase` write" is **about the no-studio case** and is untouched; the new combination writes nothing into any studio CRM.
- The `INullableTenantOwned` declaration is unchanged: a tenant that is present because of the **place** is still a tenant the aggregate is stamped with (the outbox interceptor will stamp the booking's events with the studio's tenant — consumers keyed on tenant will now *receive* events for a booking they cannot resolve a `Client` for; see §7).

## 7. Risks and what I did not measure

1. **The big one: the `ClientId` getter — and the switch in front of the readers.** `Booking.ClientId` throws for a `PlatformActor` subject. With the new combination, *every tenant-scoped consumer that reads `booking.ClientId` for a booking it received through its tenant* can now meet one. A regex count of `<booking>.ClientId` reads in `src` (non-seed, non-migration) gave me **27 reads in 23 files**; QA's regex gave **28 in 16** — the two counts differ with the pattern, they are the same order, and neither is a census. **Found in the review of QA and checked here: the readers do not reach their own `ClientId` read first.** `BookingDto.From` (`BookingDto.cs:30`) reads `b.ClientId.Value`, and it is called **16 times in 15 files**; every reader that goes through the DTO fails there, before its own line. So the DTO has to learn the subject kind (the actor's id, no `ClientId`) **in the same slice as the factory**, not later; only then are the direct readers (`AttendanceAdminClient`, `WalkInPaymentClient`, `SealedVisitConsumptionAdapter`, `SignUpListClient`, `ClassCheckoutClient`, `ParticipantReminderSweeper`, `BookingEndpoints`, `ClassClosedNotificationAdapter`, …) audited one by one. The comment at `Booking.cs:24` promised these needed no change *because they could not reach such a booking*; that stops being true. **Each reader needs a test with a rented-slot booking.**
2. **Events keyed on tenant.** Consumers of `BookingCreated`/`BookingConfirmed`/`BookingCancelled` that resolve a `Client` from the event will now see the studio's tenant with an actor subject. The grep shows ~25 handlers under `src/Web` that mention `TenantId is null` or "venue-less"; **I counted them, I did not classify them.**
3. **The duplicate-booking index** is built on the subject scalars (the comment at `Booking.cs:36–41`); I did not check whether it includes `TenantId`, so I do not claim "no migration". The columns (`SubjectKind`, `SubjectId`, nullable tenant) already exist.
4. **The payment** — `WidgetBookingClient.cs:363` reads `slot.Owner.ToSubject()`, which supports "to the owner as before" for that path only; I did not read `BookingPaymentFlow` or trace the settlement events.
5. **Gamification / LearningPaths** (`PointsOn*Handler`, `Enrollment`) branch on the subject kind; not read.
6. **Not measured:** `CreateWalkInBookingCommand` and the walk-in payment (`WalkInPaymentClient`) against the new combination; `WalkInAdmissionClient` itself is now row #10 of §4.

## 8. Slices, if the owner agrees

(a) this note + the reviewer's pass + the owner's word → (b) domain: the factory, the two implications, **and `BookingDto` made subject-aware (the switch of §7.1)**, tests — **no caller yet** → (c) the selector in Web, behind the existing behaviour (rented slots still refused) → (d) the readers, **one PR per group with a rented-slot test each**, because §7.1 is where this fails → (e) switch the route on, delete `booking.not_a_venueless_slot`, amend DEC-119, update `docs/domain/aggregates.md`.
Order matters: **the readers (d) are made safe before the route (e) is opened**, never the reverse, or a rented-class booking reaches a reader that throws.

**The gate before (b) (owner, 2026-10-18, DEC-368 item 19).** Code starts after this note (#7926) has been reviewed by someone who is not its author. If the reviewer sees a **privacy question** (who sees what), the code does not start and the question goes to the owner. If there is none, the reviewer writes in the chat `#7926 review ok, приватность без вопросов` and the code starts, in the slices above.

## 9. Questions for the owner — **decided (owner, 2026-10-19)**

The owner answered all four on 2026-10-19. Each decision is recorded verbatim-in-effect below; where a decision confirms this note's working assumption it is marked so, and where it changes the build it says what changes.

1. **Q1 — what the hall-owner studio (not the leader) sees.** *Decision: the **count of the class, no names**.* Confirms this note's assumption (§5) and aligns with roster slice 3 of #7674: the hall-owner host sees how many are booked, never a name; the leading practitioner sees the people. Not the narrower "only a number in the day of the hall" and not "nothing".
2. **Q2 — a phone/guest (today an *unlinked* host `Client`) on a practitioner's rented class.** *Decision: the **account is created at the moment of booking**, as for a venue-less class* — a `PlatformActor` + `StudentProfile` are formed on booking; there is **no separate prior-registration step** gating the booking. Satisfies the issue DoD ("a guest on a teacher's slot must get an account") without blocking the booking. Call points #2 and #4 (§4) route by owner and mint the actor+account inline rather than an unlinked studio `Client`.
3. **Q3 — may a studio membership pay for a practitioner's rented class?** *Decision: **no — a membership stays `Client`-scoped**.* A membership is a studio product; a practitioner's class in the studio's hall is paid by its own means, never by the studio membership. `MembershipPurchaseClient:187` is **unchanged** by this work (it keeps minting the studio `Client` that buys the membership); the membership-purchase path is simply not a route for a rented-class booking.
4. **Q4 — is the studio notified of a booking in a rented class?** *Decision: **the practitioner alone**; the studio is **not** notified.* Consistent with "the studio sees no name and nothing is written to its CRM" (§5): the practitioner gets the «нова запис», the studio does not. The §7.2 event-keyed-on-tenant audit must ensure no studio-facing «new booking» notification handler fires for a `PlatformActor` booking that carries the place's tenant.

**Still gating code** (not part of §9, kept here so the note is self-contained): (i) the explicit owner word to begin the code slices of §8, and (ii) #7480 is formally **blocked-by #7474** (cancellation rework) — its cancel-by-owner change (§4 row 9) sits on top of #7474, so slice (d)'s cancel caller must not land before #7474. Slices (b)/(c) (the factory, the two implications, `BookingDto` made subject-aware, and the Web selector behind the existing refusal) do **not** touch cancellation and are not gated by #7474.
