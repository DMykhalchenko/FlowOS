// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Microsoft.Extensions.Logging;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

namespace FlowOS.Web.Scheduling;

// The view model for the event-detail surface (T1a): scheduling-owned slot detail (GetEventDetail,
// #1647) stitched with the studio name and the Booking-owned confirmed count.
public sealed record EventDetailViewModel(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    // #6523 — nullable: a venue-less slot (DEC-107/109) has none. GetAsync stays a read either way;
    // every tenant-scoped field on this record (StudioSlug, IsBookingOpen, CancellationWindow, ...)
    // degrades to "not applicable" rather than the whole read throwing (see GetAsync's null-tenant
    // branch). The booking/payment/membership/attendance METHODS on this client still require a real
    // tenant (RequireTenantId, #4952) — that is unchanged and correctly out of this issue's scope.
    Guid? TenantId,
    string InstructorDisplayName,
    Guid? InstructorActorId,
    int Capacity,
    int Booked,
    string Status,
    string? HallName,
    // The slot's price in kopecks (#2245): null = no price row, 0 = «Безкоштовно», >0 = UAH amount.
    long? PriceKopecks,
    // A longer class blurb (#2247); null = no description block.
    string? Description = null,
    // The class cover image URL (#2095); null = no image, the hero renders its empty state.
    string? CoverImageUrl = null,
    // The photo of the hall the class is held in (#3304). Carried separately from CoverImageUrl on
    // purpose — see EventDetailDto.HallPhotoUrl for why folding the two would be a bug, not a shortcut.
    string? HallPhotoUrl = null,
    // #3812 — same field the storefront's StudioNapProfile/StudioPublicHomeClient already read
    // (Tenant.IsBookingOpen(now) / Tenant.BookingOpensAtUtc, #3745/#3763): carried together so this
    // surface's gate message and the storefront's cannot drift into two different dates for one studio.
    bool IsBookingOpen = true,
    DateTimeOffset? BookingOpensAtUtc = null,
    // #4801 — the studio's public page slug, so the studio name can link out (`/s/{Slug}`). Null when
    // the tenant has no usable slug or is not Active — the same gate StudioPublicHomePage's own lookup
    // would refuse, so this surface never offers a link the destination page would 404 or hide.
    string? StudioSlug = null,
    // #4801 — the teacher's public practitioner-profile slug (`/p/{Slug}`). Null when there is no named
    // teacher, the teacher has no PractitionerProfile at all, or that profile isn't Active — mirrors
    // GetPublicProfileBySlugQuery's own visibility gate so the link and the page it points to agree.
    string? InstructorProfileSlug = null,
    // #5621 — the studio's own cancellation-window setting, resolved once here (GetAsync already loads
    // the tenant) so the dock gate and the body's own notice read the same value CancelAsync passes to
    // CancelBookingCommand, never a literal.
    TimeSpan CancellationWindow = default,
    // #6523 — the PlatformActorId of a venue-less slot's owning practitioner (EventDetailDto.Owner,
    // DEC-094 rule 1), set only when TenantId is null and Owner.Kind == Practitioner. This is the
    // ownership signal EventDetail.razor uses for "the viewer owns this" on a venue-less slot —
    // InstructorActorId cannot serve that role there (always null: no StudioInstructor row can exist
    // with no tenant, #2719). Always null on a tenant-scoped slot; ownership there stays _canEdit.
    Guid? OwnerActorId = null,
    // #6611 — the studio's logo reference (Tenant.LogoRef), so the people pair can draw the studio face.
    // Null when the studio has no logo (the row falls back to the studio's initial) and always null on a
    // venue-less slot, which has no studio. The same field StudioPublicHomeClient/PublicScheduleClient read.
    string? StudioLogoRef = null,
    // #6613 — a venue-less event's typed address (EventDetailDto.Location); null on a tenant-scoped slot.
    string? Location = null,
    // #6692 — the teacher's face (FlowOSUser.AvatarRef via IPersonAvatarClient): the slot's instructor, or for
    // a venue-less slot the owning practitioner. Null = no photo, the row falls back to the initial.
    string? TeacherAvatarRef = null,
    // #6767 — the slot's ScheduleEventType name (EventDetailDto.EventType). "Individual" has one seat, so the
    // sheet shows the one participant instead of a fill indicator and offers no waitlist.
    string EventType = "Class",
    // #6978 / DEC-163 — "InPerson" | "Online" (EventDetailDto.Format). Online: no hall, «Місце» reads «Онлайн», and
    // «Приєднатись» appears for a confirmed participant inside the join window. Never carries the link.
    string Format = "InPerson",
    // #7776 / D16-A1 — the place's declared conditions as a short strip: the first few names (pinned first,
    // GetPlaceConditionsHandler.Badges) and how many exist. Null / 0 = nothing declared, or a venue-less slot —
    // the sheet draws no strip.
    IReadOnlyList<string>? ConditionBadges = null,
    int ConditionsTotal = 0,
    // EventFollower (owner, 2026-10-22): the PUBLIC address of the space and the walk to its shelter — the same facts `/s/{Slug}` shows. Null when the space declared none, or on a venue-less slot.
    string? StreetAddress = null,
    string? AddressLocality = null,
    int? ShelterMinutes = null,
    // #7476 / #7479 — what to bring, from the slot; null = nothing.
    string? WhatToBring = null,
    // D52-P8, #7444 — «Уточнення» of the space's address, shown after the address on EventStudent's place line; null is none.
    string? AddressNote = null,
    // #7377 / DEC-233 — confirmed bookings that attend IN PERSON, for a hybrid class: the hall's seats are Capacity minus this, never minus Booked
    // (the online part has no limit). 0 and unused for a class that is not hybrid.
    int HallBooked = 0,
    // #7377 — the platform name of the room (EventDetailDto.MeetingProvider), for the row under the hybrid segment; never the link.
    string? MeetingProvider = null,
    // #10379 / DEC-409 — the planned outage of the premises' queue that overlaps this class, as information only («за графіком не буде 18:00–22:00»); null = nothing to say
    // (flag off, online, no queue, no data, data older than 24 h, another day). Never a status, a rule or a notification.
    EventPowerOutage? PowerOutage = null,
    // #10828 (boards SlotPaused, SlotAlarm): when a Paused class goes on («Пауза · продовжимо о 12:40») and when the alarm that holds the class began («Тривога · з 12:20»); null otherwise.
    DateTimeOffset? ResumeAtUtc = null,
    DateTimeOffset? AlarmSinceUtc = null,
    // #7673 — the leader's switch, or the discipline's default: a confidential class is on no public surface, so its link card is none (#11351).
    bool Confidential = false,
    // #11698 — the practitioner who owns a class held in a studio's hall she rents; null on every other class. Kept apart from OwnerActorId, which means «a class with no studio».
    Guid? RentedOwnerActorId = null,
    // #11698 — «hall · space» of the hall the owner's class rents: the one it is held in, or the one her draft plans (#11695); null on every other class.
    string? RentedPlace = null,
    // D52-X85 (#7669): the class's two discipline slugs, in the parts' order; null for a class of one.
    IReadOnlyList<string>? Disciplines = null)
{
    public bool IsOnline => Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online);

    public bool IsHybrid => Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid);

    public int HallRemaining => Math.Max(0, Capacity - HallBooked);

    public bool IsIndividual => EventType == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleEventType.Individual);

    public int Remaining => Math.Max(0, Capacity - Booked);
    public bool IsFull => Capacity > 0 && Booked >= Capacity;

    // #3304 — what the hero actually shows. A class with no cover of its own is not imageless: it happens
    // in a room, and the room has a photo. The empty-state tile is reserved for the case where neither
    // exists, which is the only case where there is genuinely nothing to show.
    public string? HeroImageUrl => string.IsNullOrEmpty(CoverImageUrl) ? HallPhotoUrl : CoverImageUrl;
}

// How the student chose to settle (T1b). Booking is created regardless — presence constitutes the act;
// payment is separate (T2). FromMembership draws a visit; PayNow/PayAfter defer the money.
public enum BookingPayTiming { FromMembership, PayNow, PayAfter }

/// <summary>The planned outage window(s) of a class's premises as text («18:00–22:00»), and whether the premises declared a generator.</summary>
public sealed record EventPowerOutage(string Windows, bool HasGenerator);

// #7377 — what became of a change of how the student attends: HallFull is the typed refusal of moving into a full hall, ClassStarted the one after the start.
public enum AttendanceChangeOutcome { Changed, HallFull, ClassStarted, Failed }

// #3812 — BookingNotOpen is distinct from Failed: RegisterAsync/JoinWaitlistAsync already asked
// Tenant.IsBookingOpen and refused correctly, but returning the same Failed as any other error
// collapsed a known, dated reason into the generic «Не вдалося записатися» notice.
// #5569 — BookedPaymentDue is distinct from Booked, and the difference is the whole of that bug: the
// booking is created either way (presence = the act), but this outcome says the student's «Оплатити
// зараз» — or the studio's Required policy — is still owed a checkout, so the caller must open the pay
// step rather than land on «успішно записано». Before it, `timing` reached RegisterAsync and was never
// read: both answers to the body's pay question did exactly the same thing.
public enum RegisterOutcome { Booked, Waitlisted, NotFound, Failed, BookingNotOpen, BookedPaymentDue }

// DEC-274 item 2 (#7474): after the window a cancellation succeeds WITHOUT a refund; ClassStarted is the one
// refusal left on time (a started class has no seat to release).
public enum CancelOutcome { Cancelled, CancelledWithoutRefund, ClassStarted, Failed }

// #3402 — whether an existing booking still needs an online payment.
//
// ADR-0017 / #3443 — the money half of this decision is `PaymentStatusView.CanOpenCheckout`, deliberately
// not restated here: it is what stops the #3414 double charge (a rescheduled booking has no settlement row
// of its own, and reading "no row under my key ⇒ unpaid" is precisely what offered a second full charge),
// and the belt to this in InitiateBookingPaymentAsync must ask it in the same words. What belongs to the
// Web layer is only `Flow` — tenant policy and provider connectivity, which are not money state.
// `Status` used to ride along here as the thing NeedsPayment read; it is gone because nothing reads it
// now, and a field that only looks load-bearing is worse than none. PaymentStatusView still carries it for
// the surface that genuinely displays a payment's state (BookingPage's post-checkout return).
// #3637 — `CanPay`, not `CanOpenCheckout`: there are TWO routes to a working checkout now (open a first one,
// or resume the one already opened and abandoned), and a surface offering the key must not implement half of
// them. Naming the field after one route is what made the key vanish the moment a student left the page.
// #5745 — Mark mirrors the feed card's own BookingPaymentMark (#5622), so the detail screen states
// how a booking is covered (Оплачено/Очікує оплату/Абонемент/Повернено) in the same terms as the card,
// instead of the bare price with no status the bug found.
public sealed record BookingPaymentState(BookingPayFlow Flow, long PriceKopecks, bool CanPay, bool HasOutstandingDebt, BookingPaymentMark Mark = BookingPaymentMark.None, long? OrderAmountDueKopecks = null, DateTimeOffset? PayByUtc = null, bool OnSiteAvailable = true, IReadOnlyList<PaymentProvider>? OnlineProviders = null)
{
    public bool NeedsPayment => Flow != BookingPayFlow.StudioOnly && CanPay;

    // #3637 — what anything that OFFERS a pay key, or diverts a page to one, must ask instead of
    // NeedsPayment. The difference is a real double charge, not a nicety.
    //
    // `CanPay` reads a missing order as "may be owed", because the caller is the one who knows the price.
    // That is right for a payer who has already declared intent, and wrong for deciding whether to raise
    // the subject at all — which used to matter because the commonest reason an order was missing was
    // that NOTHING was owed: a membership, an unpriced or zero-priced class, a trial.
    //
    // #3656 closed that reading rather than just documenting it. `OrderOnBookingConfirmedHandler` no
    // longer returns early for any of those cases — it provisions a ZERO-debt order instead (the same
    // tombstone shape `RecordCompCommand` uses for a comp), so `HasOutstandingDebt` now reads them
    // correctly through `OutstandingKopecks == 0`, not through the "no order" ambiguity `CanPay` exists
    // to tolerate. A missing order today means the `BookingConfirmed` outbox event has not drained yet —
    // a real "may be owed, ask" case, not an exemption — which is exactly what `CanPay` is for.
    //
    // #3678 — the previous version of this comment claimed the trial exemption before it was true in the
    // handler, and that false sentence is the reason #3674 went unnoticed: `BookingConfirmed` carried no
    // trial marker at all, so the handler could not have skipped a trial however much this comment said
    // it did. A plausible sentence in the place people consult is worse than no sentence — it answers the
    // question and stops the reading. Kept as a warning against restating handler behaviour here instead
    // of pointing at it.
    public bool OwesPayment => NeedsPayment && HasOutstandingDebt;
}

/// <summary>#6709 — the viewer's own name and face (<c>FlowOSUser.AvatarRef</c>), for their own sign-up row.</summary>
public sealed record MyParticipantView(string DisplayName, string? AvatarRef);

public interface IEventDetailClient
{
    Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken);
    Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, CancellationToken cancellationToken);

    // #7377 / DEC-233 — the same booking with the student's choice on a hybrid class («У залі» / «Онлайн»). Null is no choice: a hybrid class
    // then books in the hall (AttendanceModeDefaults). A default member so a double that predates the choice keeps compiling.
    Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, AttendanceMode? attendanceMode, CancellationToken cancellationToken)
        => RegisterAsync(slotId, actor, timing, cancellationToken);

    // #5569 — the pay flow for a slot with no booking yet, so the booking step can offer only the timings
    // it can actually honour. The pay-timing question used to be gated on the price alone, which offered
    // «Оплатити зараз» in a studio with no connected provider (nothing to charge with) and offered
    // «Оплатити пізніше» under a Required policy (a choice the policy does not grant). Same read as
    // GetBookingPaymentStateAsync's Flow half and BookingPage.razor's own PayFlow — they must not drift.
    Task<BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken cancellationToken);

    // #6668 — whether this slot's payee is a seeded DEMO space: it has a Connected LiqPay connection whose
    // credential is the declared placeholder (#3881), which BookingPaymentFlowResolver therefore counts as
    // unable to charge. Asked beside GetBookingPayFlowAsync so the surface can SAY why «pay now» is absent
    // («Демо-простір: онлайн-оплата вимкнена») instead of silently showing fewer options. A default member so
    // every other implementer and fake stays unchanged; only the real client answers true.
    Task<bool> IsDemoSpaceAsync(Guid slotId, CancellationToken cancellationToken) => Task.FromResult(false);

    // #3172 — whether this viewer holds a usable membership for the slot's tenant, so the booking step
    // offers «Оплатити з абонемента» ONLY to someone who actually has one (the option used to be shown to
    // everyone). Read-only: it looks the client up by linked actor (never creates one) and returns false
    // when there is no linked client and when no membership is usable.
    Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken);

    // #10655 (board EventQueue, owner 17.11) — what the viewer's usable membership would hold after this class is taken, for the queue body's payment line; null = pays per class.
    // Read-only like HasUsableMembershipAsync; a default so every double that never resolves a membership says «none».
    Task<FlowOS.Web.Booking.MembershipVisitsLeft?> GetMembershipVisitsLeftAfterAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<FlowOS.Web.Booking.MembershipVisitsLeft?>(null);

    // #6815 — the viewer holds a usable membership that does not cover this individual session, so the booking
    // step can say why it is not offered. Read-only like HasUsableMembershipAsync; a default so a client that
    // never resolves a membership (a fake, a venue-less stub) answers "no note" without restating it.
    Task<bool> HoldsNonCoveringMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(false);
    Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken);
    // The actor's active booking for this slot (read-only — does not create a CRM client), or null.
    Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken);

    // #11737 — whether that booking was made as the person's own actor (no studio client behind it): such a booking of a class in a rented hall is not the studio's to move, so
    // the sheet offers no «Перенести». A default so a double that knows nothing of the route draws the key as before.
    Task<bool> IsMyBookingActorKeyedAsync(Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(false);

    // D52-X70 (#12332) — whether the viewer's own booking of this class was moved by them after the cancellation deadline: cancelling it returns nothing. A default for doubles.
    Task<bool> IsMyBookingMovedLateAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(false);

    // #7377 / DEC-233 item 4 — how the viewer attends their own booking of a hybrid class, or null when they hold none. Defaults so a client that knows
    // nothing of the choice — and every existing test double — draws no control.
    Task<AttendanceMode?> GetMyAttendanceModeAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<AttendanceMode?>(null);

    // D52-X76 / #10828 layer 4 — what the attendance record says about the VIEWER on this class («Відмітка: є / немає» on the sheet of a class that has begun). Only the viewer's
    // own part is read, against the class's own tenant; a double that knows nothing of attendance says NotYet.
    Task<FlowOS.Modules.Attendance.Application.Queries.StudentMark> GetMyMarkAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(FlowOS.Modules.Attendance.Application.Queries.StudentMark.NotYet);

    // The viewer moves their OWN booking between the hall and online until the class starts. The booking is found from the actor, never taken from the
    // caller, so a booking id of someone else cannot be changed through here.
    Task<AttendanceChangeOutcome> ChangeMyAttendanceModeAsync(Guid slotId, PlatformActorId actor, AttendanceMode mode, CancellationToken cancellationToken)
        => Task.FromResult(AttendanceChangeOutcome.Failed);

    // #8762 layer 9 — the viewer's OWN place in this class's queue, or null (they do not wait for it). Defaults so a client that knows nothing of queues, and every existing test double, shows nothing.
    Task<FlowOS.Web.Booking.StudentQueuedEntryDto?> GetMyQueueEntryAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<FlowOS.Web.Booking.StudentQueuedEntryDto?>(null);

    // #8762 layer 9 — leaves one of the viewer's own queues; false when the entry is not theirs or is already gone.
    Task<bool> LeaveMyQueueAsync(Guid entryId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(false);

    // #7353 layer 2 (board TakeSeat) — the seat OFFERED to the viewer for this class, the answer to it, and the booking's half of «Взяти місце».
    // Defaults (no offer, nothing answered) so a client that knows nothing of offers — and every existing test double — draws no sheet.
    Task<FlowOS.Web.Booking.StudentSeatOfferDto?> GetMyOfferAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<FlowOS.Web.Booking.StudentSeatOfferDto?>(null);

    Task<bool> AcceptMyOfferAsync(Guid slotId, Guid entryId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(false);

    Task<bool> DeclineMyOfferAsync(Guid slotId, Guid entryId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(false);

    // #6978 / DEC-163 — the guarded join-link read for an ONLINE class. A default (NotAvailable) so a client that
    // knows nothing about online classes — and every existing test double — still draws no key and no line.
    Task<FlowOS.Web.Booking.OnlineJoinResult> GetOnlineJoinAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(FlowOS.Web.Booking.OnlineJoinResult.NotAvailable);

    // #7368 — the dock key's server step: the same read as GetOnlineJoinAsync, but it also records the join
    // (publishing OnlineJoined) when the link is revealed to a confirmed participant. Default NotAvailable so
    // a client that knows nothing of online classes — and every existing test double — does nothing.
    Task<FlowOS.Web.Booking.OnlineJoinResult> JoinOnlineAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(FlowOS.Web.Booking.OnlineJoinResult.NotAvailable);

    // #7376 (D17-O6) — «у кімнаті · записані · ще ні» for the host of a running online class; null for everyone else (default: a client that
    // knows nothing of online classes, and every existing test double, shows nothing).
    Task<FlowOS.Web.Booking.OnlineRoomView?> GetOnlineRoomAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<FlowOS.Web.Booking.OnlineRoomView?>(null);

    // #6709 — the viewer's OWN face and name, for the one row a booked student sees in the sign-up area. The
    // viewer's own profile, never the sign-up list: this discloses nobody else and no contact data. Null
    // when the profile cannot be read; a default so a test double that does not care stays valid.
    Task<MyParticipantView?> GetMyParticipantAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<MyParticipantView?>(null);

    // #3674 — is the booking behind this reference itself a free trial? Distinct from
    // GetTrialEligibilityAsync, which asks whether a NEW trial could still be claimed: eligibility rightly
    // flips false the moment the trial is used (a returning student has a prior confirmed booking in the
    // discipline), but the booking that used it stays a trial, and the price row must keep saying so —
    // otherwise a student who paid nothing sees the slot's full price with no word telling them it is
    // free. Ownership is asserted the same way InitiateBookingPaymentAsync does: read-only, never mints a
    // CRM client, and false for a booking the actor does not own.
    // #5000 — IsDiscounted rides alongside IsTrial so a booking made under a Discounted-mode policy keeps
    // showing Detail.DiscountedTrialBadge after IsTrial alone would only justify Detail.TrialBadge.
    Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken);
    Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken);

    // #3259 — is this slot a FREE TRIAL for this viewer (an eligible newcomer)? Read-only: never mints a CRM
    // client just to show a badge (mirrors HasUsableMembershipAsync). TrialApplies is false when the class is
    // not priced, has no discipline, the studio's trial policy is off, or the viewer already has a confirmed
    // booking in the discipline. A viewer with no linked client is a true newcomer (no bookings) and rests on
    // policy alone.
    // #5000 — returns the full struct, not just TrialApplies, so a caller can tell a Discounted-mode trial
    // (Detail.DiscountedTrialBadge) from a Free-mode one (Detail.TrialBadge), matching BookingPage.razor.
    Task<FlowOS.Web.Booking.TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken);

    // #3402 — whether an existing booking on this slot still needs an online payment. Returns null when
    // there is no active booking to ask about (mirrors GetMyBookingIdAsync's null-means-nothing shape).
    Task<BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken);

    // #3402 — gets a real LiqPay checkout for an EXISTING booking (the defect that closed: the in-app booking
    // flow never called this at all). #3637 — it now also RESUMES: a booking whose checkout was opened and
    // abandoned gets that same checkout back, rather than the dead end it used to be. Returns null when the
    // class isn't priced or the debt behind it cannot be charged — settled already, or the existing attempt
    // is no longer resumable. The caller should have checked BookingPaymentState.NeedsPayment first; this is
    // the belt to that suspenders.
    Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
        Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
        string returnUrl, CancellationToken cancellationToken);

    // #11046 — the same checkout with the acquirer the payer chose when the owner has two connected (board PayTwoOnline). A default member, so a client that has no chooser is unchanged: it ignores the choice.
    Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
        Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
        string returnUrl, PaymentProvider? provider, CancellationToken cancellationToken)
        => InitiateBookingPaymentAsync(slotId, bookingId, actor, callbackUrl, monobankWebHookUrl, returnUrl, cancellationToken);

    // #9365 (DEC-396) — the same checkout for a guest with no account: no actor, the booking is the one the personal link's token names
    // (resolved here, never taken from the caller), the payer is that booking's unlinked CRM client. Null as above, and for a token that
    // names nothing or a booking that is cancelled.
    Task<OnlineCheckoutResult?> InitiateGuestBookingPaymentAsync(
        string token, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken);

    // #4471 — the practitioner's own conflict indicator (Feature #4401's read-only surfacing half):
    // does this session overlap one of the instructor's personal-calendar busy blocks?
    // GetPractitionerCalendarConflictsHandler.HandleAsync composes Practitioner (busy blocks) with
    // Scheduling (this actor's own commitments) — neither module may reference the other, so the
    // composition lives here in the Web layer, same as the handler's own doc comment says. Passing
    // (startUtc, endUtc) as the query window is exact: GetByInstructorIdsAndDateRangeAsync matches
    // StartUtc >= from && StartUtc < to, so this session's own [StartUtc, EndUtc) always includes itself.
    // #4776 — returns the matching conflict (carrying the busy block's own time window), not a bare bool,
    // so the caller can name the conflicting time instead of a "conflicts" banner with nothing to check.
    Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(
        Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken);

    // #8251 — the host's «Скасувати» on the dock (EventOwner / EventTeacher): the same CancelSlotCommand SlotDetail and the edit form send, from the sheet that has the class open. A tenant
    // class is cancelled under its tenant; a venue-less one (tenantId null) under the practitioner who owns it, the handler re-checking that. A default so a test double that does not care stays valid.
    // DEC-405 (#10302) — `outcomes` is what the host chose for each PAID booking in the cancel step (booking id → outcome); null or empty = no choice, which refunds.
    Task CancelClassAsync(TenantId? tenantId, PlatformActorId actorId, Guid slotId, string reasonCode, IReadOnlyDictionary<Guid, ClassCancelOutcome>? outcomes, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    // DEC-405 (#10302) — the paid, live bookings of a studio class, for the cancel step's choice rows; empty for a class with no studio (no money runs through one) and for a test double.
    Task<IReadOnlyList<PaidBookingForCancel>> GetPaidBookingsForCancelAsync(TenantId? tenantId, Guid slotId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PaidBookingForCancel>>([]);

    // DEC-255 D21-S5 (#7432) — null unless THIS booking was made before the class's leader was replaced, still stands, and the class has not begun: the same conditions
    // Booking.CancelBecauseLeaderReplaced ends in, asked beforehand so the sheet offers only what the aggregate accepts. A default so a test double that does not care stays valid.
    Task<LeaderReplacedOffer?> GetLeaderReplacedOfferAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken)
        => Task.FromResult<LeaderReplacedOffer?>(null);

    // «Скасувати безкоштовно» of that offer: the start and the moment the leader was replaced are read HERE from the slot, never taken from the page. The reason is `leader_replaced`.
    Task<CancelOutcome> CancelBecauseLeaderReplacedAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken)
        => Task.FromResult(CancelOutcome.Failed);

    // #8251 (EventOwnerDraft) — the host's «Відкрити запис» on a draft: the same OpenSlotForBookingCommand the schedule list's sheet sends, under the tenant for a studio draft and under the owning
    // practitioner for a venue-less one (the handler re-checks the owner). A default so a test double that does not care stays valid.
    Task OpenClassAsync(TenantId? tenantId, PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
        => throw new NotSupportedException();
}

// DEC-255 D21-S5 (#7432, board SubstStudent): a booked person's offer when the leader of a class was replaced AFTER they booked it — who leads now and who was meant to, until the class
// starts they may stay or leave free. `OriginalLeaderName` is null when that roster entry is gone (the line then names only who leads).
public sealed record LeaderReplacedOffer(string LeaderName, string? OriginalLeaderName);

// DEC-405 (#10302) — one row of the cancel step: a live booking whose payment settled. CanKeepAsMembership is false for a booking with no CRM client in the place, which can only be refunded.
public sealed record PaidBookingForCancel(Guid BookingId, string DisplayName, long AmountKopecks, bool CanKeepAsMembership);

public sealed class EventDetailClient : IEventDetailClient
{
    // ADR-0014 (#2454): each operation resolves its handlers/repositories from a fresh DI child scope
    // instead of constructor-injecting them, so overlapping calls from the event-detail pane and the
    // master feed/calendar on the same Blazor circuit never share (and race on) the one circuit-scoped
    // DbContext — the #2453 hazard. Every method opens ONE scope and resolves everything it needs from it,
    // so a resolve→membership→create sequence still shares a single DbContext within the call.
    private readonly IServiceScopeFactory _scopeFactory;

    public EventDetailClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    // #4952/DEC-109 — every method on this client assumes a tenant (attendance, following,
    // rescheduling, membership, payment-rail resolution), and none of that is wired for a venue-less
    // slot yet — deliberately out of #4952's own scope (a venue-less slot can be CREATED but not yet
    // BOOKED end-to-end). One named guard, not eleven uncontrolled `detail.TenantId!.Value` null-forgives,
    // so a venue-less detail reaching this client fails with a domain error a caller can recognise,
    // rather than a generic InvalidOperationException indistinguishable from a real bug.
    private static TenantId RequireTenantId(EventDetailDto detail) =>
        detail.TenantId is { } tenantId
            ? new TenantId(tenantId)
            : throw new InvalidOperationException("booking.venue_less_slot_not_yet_bookable");

    // #7475 (DEC-274 item 3, DEC-094) — the cancellation window is the slot OWNER's: a practitioner's own setting
    // for a slot with no studio and for a class they rent a hall for, the studio's for a studio's own slot.
    // The same value gates the key and prints «безкоштовно до HH:mm», so the sheet and CancelAsync both read it here.
    internal static async Task<TimeSpan> OwnerCancellationWindowAsync(
        IServiceProvider sp, EventDetailDto detail, int? studioHours, CancellationToken cancellationToken)
    {
        if (detail.Owner.Kind == SlotOwnerKind.Practitioner)
        {
            var profile = await sp.GetRequiredService<IPractitionerProfileRepository>()
                .FindByActorAsync(new PlatformActorId(detail.Owner.Id), cancellationToken).ConfigureAwait(false);
            return SlotOwnerCancellationWindow.Resolve(detail.Owner.Kind, profile?.CancellationWindowHours, studioHours: null);
        }

        var hours = studioHours
            ?? await sp.GetRequiredService<ITenantStatusQuery>()
                .GetCancellationWindowHoursAsync(RequireTenantId(detail), cancellationToken).ConfigureAwait(false);
        return SlotOwnerCancellationWindow.Resolve(detail.Owner.Kind, practitionerHours: null, hours);
    }

    public async Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return null;

        // #9975, DEC-139 — the page of an event led or owned by someone hidden everywhere (an account lock) answers «not found». Decided per person: an event with no person behind it is not touched, and while the
        // hiding projection is not seeded every person counts as hidden (fail closed).
        var hiddenEverywhere = await sp.GetRequiredService<ISchedulingHiddenActors>()
            .GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        if ((detail.InstructorActorId is { } leaderActorId && hiddenEverywhere.Hides(new PlatformActorId(leaderActorId)))
            || (detail.Owner.Kind == SlotOwnerKind.Practitioner && hiddenEverywhere.Hides(new PlatformActorId(detail.Owner.Id))))
            return null;

        // #6523 — a venue-less slot (DEC-107/109) has no tenant, so nothing below this branch
        // (booked count via a tenant-scoped repository, the tenant's own name/slug/booking-open
        // gate/cancellation window) resolves against anything. This is still a pure READ, unlike the
        // booking/payment/membership/attendance methods below RequireTenantId correctly still guards
        // (out of this issue's scope, #4952) — the owning practitioner is entitled to see their own
        // event, so this degrades every tenant-scoped field to "not applicable" instead of throwing.
        if (detail.TenantId is null)
        {
            string? venuelessInstructorProfileSlug = null;
            if (detail.InstructorActorId is { } venuelessInstructorActorId)
            {
                var venuelessProfile = await sp.GetRequiredService<IPractitionerProfileRepository>()
                    .FindByActorAsync(new PlatformActorId(venuelessInstructorActorId), cancellationToken)
                    .ConfigureAwait(false);
                if (venuelessProfile is { IsLinkable: true })
                    venuelessInstructorProfileSlug = venuelessProfile.Slug.Value;
            }

            // Cross-tenant BY DESIGN (IBookingRepository.CountConfirmedForSlotsAsync's own doc comment):
            // a SlotId is globally unique, so a venue-less slot's confirmed count is reachable with no
            // TenantId to key on — the same read the feed's booked-count enrichment already uses.
            var venuelessBooked = await sp.GetRequiredService<IBookingRepository>()
                .CountConfirmedForSlotsAsync([new SlotId(slotId)], cancellationToken)
                .ConfigureAwait(false);

            // #6613 — a venue-less slot has no StudioInstructor row, so InstructorDisplayName is always
            // empty; the person the participant meets is the owning practitioner.
            var venuelessTeacherName = detail.InstructorDisplayName;
            if (string.IsNullOrWhiteSpace(venuelessTeacherName) && detail.Owner.Kind == SlotOwnerKind.Practitioner)
            {
                var ownerProfile = await sp.GetRequiredService<IPractitionerProfileRepository>()
                    .FindByActorAsync(new PlatformActorId(detail.Owner.Id), cancellationToken)
                    .ConfigureAwait(false);
                venuelessTeacherName = ownerProfile?.DisplayName ?? string.Empty;
            }

            var venuelessTeacherActorId = detail.InstructorActorId
                ?? (detail.Owner.Kind == SlotOwnerKind.Practitioner ? detail.Owner.Id : (Guid?)null);

            return new EventDetailViewModel(
                SlotId: detail.SlotId,
                Title: detail.Title,
                StartUtc: detail.StartUtc,
                EndUtc: detail.EndUtc,
                StudioName: string.Empty,
                TenantId: null,
                InstructorDisplayName: venuelessTeacherName,
                InstructorActorId: detail.InstructorActorId,
                Capacity: detail.Capacity,
                Booked: venuelessBooked.GetValueOrDefault(new SlotId(slotId)),
                Status: detail.Status,
                HallName: detail.HallName,
                PriceKopecks: detail.PriceKopecks,
                Description: detail.Description,
                CoverImageUrl: detail.CoverImageUrl,
                HallPhotoUrl: detail.HallPhotoUrl,
                // #12796 — no studio, so no studio gate: the slot's own status is what CreateVenuelessBookingCommand reads.
                IsBookingOpen: detail.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen),
                BookingOpensAtUtc: null,
                StudioSlug: null,
                InstructorProfileSlug: venuelessInstructorProfileSlug,
                CancellationWindow: await OwnerCancellationWindowAsync(sp, detail, null, cancellationToken).ConfigureAwait(false),
                // DEC-094 rule 1 — WHO owns the event; a Practitioner-kind owner is the only kind a
                // null-tenant slot can carry (DEC-109). This is the signal EventDetail.razor uses to
                // recognise "the viewer owns this" with no InstructorActorId to key on (a venue-less
                // slot has no StudioInstructor row to assign one from, #2719).
                OwnerActorId: detail.Owner.Kind == SlotOwnerKind.Practitioner ? detail.Owner.Id : null,
                Location: detail.Location,
                TeacherAvatarRef: await TeacherAvatarAsync(sp, venuelessTeacherActorId, cancellationToken).ConfigureAwait(false),
                EventType: detail.EventType,
                WhatToBring: detail.WhatToBring,
                HallBooked: await HallBookedAsync(sp, detail, slotId, cancellationToken).ConfigureAwait(false),
                MeetingProvider: detail.MeetingProvider,
                Confidential: detail.Confidential,
                RentedPlace: await PlannedRentedPlaceAsync(sp, detail, slotId, cancellationToken).ConfigureAwait(false),
            Disciplines: ClassDisciplines(detail));
        }

        var tenantId = RequireTenantId(detail);
        var booked = await sp.GetRequiredService<IBookingRepository>()
            .CountConfirmedForSlotAsync(tenantId, new SlotId(slotId), cancellationToken)
            .ConfigureAwait(false);
        var tenant = await sp.GetRequiredService<ITenantRepository>().FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var conditions = await ConditionBadgesAsync(sp, tenantId, cancellationToken).ConfigureAwait(false);

        // #4801 — the studio link. Same gate `/s/{Slug}` itself would apply: an Active tenant with a slug.
        // A Suspended/Deactivated tenant (or the defensive missing-tenant case above) yields no link rather
        // than one the destination page would refuse.
        var studioSlug = tenant is { Status: TenantStatus.Active } && !string.IsNullOrEmpty(tenant.Slug)
            ? tenant.Slug
            : null;

        // #4801 — the teacher link. Mirrors GetPublicProfileBySlugQuery's own visibility gate (Active
        // only) so this surface never offers a link to a Draft/Suspended/Deleted profile that `/p/{Slug}`
        // itself would hide. A class with no named teacher, or a teacher who never created a
        // PractitionerProfile, resolves to null the same way — no dead link (see closed #1897).
        string? instructorProfileSlug = null;
        if (detail.InstructorActorId is { } instructorActorId)
        {
            var profile = await sp.GetRequiredService<IPractitionerProfileRepository>()
                .FindByActorAsync(new PlatformActorId(instructorActorId), cancellationToken)
                .ConfigureAwait(false);
            if (profile is { IsLinkable: true })
                instructorProfileSlug = profile.Slug.Value;
        }

        // #4952 — this view model's TenantId stays required: attendance, following, rescheduling and
        // membership below all read it unconditionally, and none of those flows are wired for a
        // venue-less slot yet (out of this issue's scope). RequireTenantId above already threw for a
        // venue-less detail, so `tenantId.Value` here is never a null-forgive.
        return new EventDetailViewModel(
            detail.SlotId, detail.Title, detail.StartUtc, detail.EndUtc,
            tenant?.Name ?? string.Empty, tenantId.Value, detail.InstructorDisplayName, detail.InstructorActorId, detail.Capacity, booked, detail.Status, detail.HallName, detail.PriceKopecks, detail.Description, detail.CoverImageUrl, detail.HallPhotoUrl,
            // #3812 — same Tenant field the storefront reads (Tenant.IsBookingOpen(now) / BookingOpensAtUtc);
            // a missing tenant (should not happen, GetEventDetailHandler already resolved TenantId) defaults
            // open rather than surfacing a phantom gate.
            tenant?.IsBookingOpen(DateTimeOffset.UtcNow) ?? true, tenant?.BookingOpensAtUtc,
            studioSlug, instructorProfileSlug,
            // #5621 — the studio's own setting; a missing tenant (should not happen, see above) falls back
            // to the same default a newly-created Tenant starts at.
            await OwnerCancellationWindowAsync(sp, detail, tenant?.CancellationWindowHours ?? Tenant.DefaultCancellationWindowHours, cancellationToken).ConfigureAwait(false),
            StudioLogoRef: tenant?.LogoRef,
            TeacherAvatarRef: await TeacherAvatarAsync(sp, detail.InstructorActorId, cancellationToken).ConfigureAwait(false),
            EventType: detail.EventType,
            Format: detail.Format,
            ConditionBadges: conditions.Names,
            ConditionsTotal: conditions.Total,
            StreetAddress: tenant?.StreetAddress,
            AddressLocality: tenant?.AddressLocality,
            ShelterMinutes: conditions.ShelterMinutes,
            WhatToBring: detail.WhatToBring,
            AddressNote: tenant?.AddressNote,
            HallBooked: await HallBookedAsync(sp, detail, slotId, cancellationToken).ConfigureAwait(false),
            MeetingProvider: detail.MeetingProvider,
            PowerOutage: await PowerOutageAsync(sp, tenant, tenantId, detail, cancellationToken).ConfigureAwait(false),
            ResumeAtUtc: detail.ResumeAtUtc,
            AlarmSinceUtc: detail.AlarmSinceUtc,
            Confidential: detail.Confidential,
            RentedOwnerActorId: detail.Owner.Kind == SlotOwnerKind.Practitioner ? detail.Owner.Id : null,
            RentedPlace: detail.Owner.Kind == SlotOwnerKind.Practitioner ? RentedPlaceName.Join(detail.HallName, tenant?.Name) : null,
            Disciplines: ClassDisciplines(detail));
    }

    // #11695 — a draft that plans a rented hall carries no studio yet; the planned hall is read only for such a draft.
    private static async Task<string?> PlannedRentedPlaceAsync(IServiceProvider sp, EventDetailDto detail, Guid slotId, CancellationToken cancellationToken)
    {
        if (detail.Owner.Kind != SlotOwnerKind.Practitioner || detail.Status != nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Draft))
            return null;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        return slot?.PlannedLeasedHall is { } planned ? await RentedPlaceName.ReadAsync(sp, planned.Studio, planned.Hall, cancellationToken).ConfigureAwait(false) : null;
    }

    // Information, never a reason the class sheet fails: any missing piece (flag, queue, region, snapshot) is no line.
    private static async Task<EventPowerOutage?> PowerOutageAsync(
        IServiceProvider sp, Tenant? tenant, TenantId tenantId, EventDetailDto detail, CancellationToken cancellationToken)
    {
        if (tenant is null
            || detail.Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online)
            || sp.GetService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>() is not { } flags
            || !flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsPowerSchedule)
            || sp.GetService<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>() is not { } cities
            || !cities.TryResolveLocality(tenant.AddressLocality, out var city)
            || FlowOS.Modules.Integrations.Application.PowerSchedule.PowerScheduleRegions.RegionOfCity(city.Slug) is not { } region
            || sp.GetService<FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindowReader>() is not { } reader
            || sp.GetService<FlowOS.Modules.Platform.Application.Places.GetPlacePowerOutageHandler>() is not { } handler)
        {
            return null;
        }

        try
        {
            var place = await handler.HandleAsync(new FlowOS.Modules.Platform.Application.Places.GetPlacePowerOutageQuery(tenantId), cancellationToken).ConfigureAwait(false);
            if (place.Queue is not { } queue)
                return null;

            var windows = reader.WindowsDuring(region, queue, detail.StartUtc, detail.EndUtc);
            return windows.Count == 0 ? null : new EventPowerOutage(string.Join(", ", windows), place.HasGenerator);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            sp.GetService<ILogger<EventDetailClient>>()?.LogWarning(ex, "The outage line of slot {SlotId} could not be read; the sheet opens without it.", detail.SlotId);
            return null;
        }
    }

    // The strip is an enrichment: a place that declared nothing, or a host without the handler, is no strip —
    // never a reason the class sheet fails to open.
    private const int ConditionBadgeLimit = 4;

    private static async Task<(IReadOnlyList<string> Names, int Total, int? ShelterMinutes)> ConditionBadgesAsync(
        IServiceProvider sp, TenantId tenantId, CancellationToken cancellationToken)
    {
        var handler = sp.GetService<FlowOS.Modules.Platform.Application.Places.GetPlaceConditionsHandler>();
        if (handler is null)
            return ([], 0, null);

        try
        {
            var conditions = await handler.HandleAsync(
                new FlowOS.Modules.Platform.Application.Places.GetPlaceConditionsQuery(
                    tenantId, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName),
                cancellationToken).ConfigureAwait(false);

            return (conditions.Badges.Take(ConditionBadgeLimit).Select(b => b.Name).ToList(), conditions.Total,
                conditions.Badges.Select(b => b.ShelterMinutes).FirstOrDefault(m => m is not null));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The strip is decoration on the screen a person books from: a failing read (database, timeout) is a
            // missing strip and a warning, never a class sheet that does not open. Same pattern as the other
            // optional enrichments of this client.
            // Optional logger: resolving it must not be a second way to fail the screen this branch protects.
            sp.GetService<ILogger<EventDetailClient>>()?.LogWarning(
                ex, "Reading the place conditions of tenant {TenantId} for the class sheet failed; the strip is omitted.",
                tenantId.Value);
            return ([], 0, null);
        }
    }

    public async Task<FlowOS.Web.Booking.OnlineJoinResult> GetOnlineJoinAsync(
        Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.IOnlineJoinClient>()
            .GetAsync(slotId, actor, cancellationToken).ConfigureAwait(false);
    }

    public async Task<FlowOS.Web.Booking.OnlineJoinResult> JoinOnlineAsync(
        Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.IOnlineJoinClient>()
            .JoinAsync(slotId, actor, cancellationToken).ConfigureAwait(false);
    }

    public async Task<FlowOS.Web.Booking.OnlineRoomView?> GetOnlineRoomAsync(
        Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.IOnlineJoinClient>()
            .GetRoomAsync(slotId, actor, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string?> TeacherAvatarAsync(IServiceProvider sp, Guid? actorId, CancellationToken cancellationToken)
        => actorId is { } id
            ? await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>()
                .GetAsync(new PlatformActorId(id), cancellationToken)
                .ConfigureAwait(false)
            : null;

    public async Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        if (await IsActorClassInHallAsync(sp, slotId, cancellationToken).ConfigureAwait(false))
            return false;

        var tenant = new TenantId(tenantId);
        // Read-only: resolve the client by linked actor and NEVER create one (a mere viewer of the booking
        // step must not mint a CRM record). No linked client → no membership.
        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenant, actor, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return false;

        var membershipId = await sp.GetRequiredService<FlowOS.Web.Booking.UsableMembershipLookup>()
            .FindForAsync(tenant, client.Id.Value, slotId, cancellationToken).ConfigureAwait(false);
        return membershipId is not null;
    }

    public async Task<FlowOS.Web.Booking.MembershipVisitsLeft?> GetMembershipVisitsLeftAfterAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        if (await IsActorClassInHallAsync(sp, slotId, cancellationToken).ConfigureAwait(false))
            return null;

        var tenant = new TenantId(tenantId);
        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenant, actor, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return null;

        return await sp.GetRequiredService<FlowOS.Web.Booking.UsableMembershipLookup>()
            .FindVisitsLeftAfterAsync(tenant, client.Id.Value, slotId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> HoldsNonCoveringMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        if (await IsActorClassInHallAsync(sp, slotId, cancellationToken).ConfigureAwait(false))
            return false;

        var tenant = new TenantId(tenantId);
        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenant, actor, cancellationToken).ConfigureAwait(false);
        return client is not null
            && await sp.GetRequiredService<FlowOS.Web.Booking.UsableMembershipLookup>()
                .HoldsNonCoveringMembershipAsync(tenant, client.Id.Value, slotId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<FlowOS.Web.Booking.TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        // A trial only means anything on a priced class in a known discipline (TrialEligibilityLookup re-checks
        // this too — the guard here just avoids the client lookup when it cannot possibly apply).
        if (detail is null || detail.PriceKopecks is not > 0 || string.IsNullOrEmpty(detail.Discipline)
            || sp.GetRequiredService<ActorSlotBooker>().IsActorRouteInHall(detail.Owner, detail.TenantId, detail.Confidential))
            return FlowOS.Web.Booking.TrialEligibility.None;

        var tenantId = RequireTenantId(detail);
        // Read-only: a mere viewer must NOT mint a CRM record (mirrors HasUsableMembershipAsync). No linked
        // client ⇒ a true newcomer with no bookings, so eligibility rests on the policy + discipline alone;
        // TrialEligibilityLookup reads an empty client id as "no confirmed bookings".
        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false);

        return await sp.GetRequiredService<FlowOS.Web.Booking.TrialEligibilityLookup>()
            .ResolveAsync(tenantId, client?.Id.Value ?? Guid.Empty, slotId, detail.Discipline, detail.PriceKopecks, detail.EventType, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<RegisterOutcome> RegisterAsync(
        Guid slotId, PlatformActorId actor, BookingPayTiming timing, CancellationToken cancellationToken)
        => RegisterAsync(slotId, actor, timing, attendanceMode: null, cancellationToken);

    public async Task<RegisterOutcome> RegisterAsync(
        Guid slotId, PlatformActorId actor, BookingPayTiming timing, AttendanceMode? attendanceMode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return RegisterOutcome.NotFound;

        var tenantId = RequireTenantId(detail);

        // #7480 — a practitioner's class in this studio's hall is booked by the practitioner's route: no CRM client in this studio and none of
        // its gates (launch, email/phone confirmation, membership, trial, checkout), because the studio does not own the class (§9 Q3).
        if (sp.GetRequiredService<ActorSlotBooker>().IsActorRouteInHall(detail.Owner, detail.TenantId, detail.Confidential))
            return await RegisterOnActorRouteAsync(sp, slotId, tenantId, actor, detail, timing, attendanceMode, cancellationToken).ConfigureAwait(false);

        // #3745 — the launch gate. This path is reachable from /calendar, /me/event/{id}, /me/feed —
        // every one of them [Authorize] only, none scoped to the public storefront — so a signed-in
        // visitor reaches CreateBookingCommand here independently of the storefront's own refusal
        // (PublicScheduleClient.GetSlotDetailAsync). Caught in review on PR #3759 (Yoda): this POST is a
        // door of its own, the same reasoning PublicBookingEndpoints' POST /book already applies to
        // itself even though its sibling GET /slots refuses first.
        var bookingOpen = await sp.GetRequiredService<ITenantStatusQuery>()
            .IsBookingOpenAsync(tenantId, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        if (!bookingOpen)
            return RegisterOutcome.BookingNotOpen;

        // DEC-032: booking the slot resolves/creates the CRM client linked to this actor (consent).
        if (await TryResolveClientAsync(sp, tenantId, actor, cancellationToken).ConfigureAwait(false) is not { } crmClientId)
            return RegisterOutcome.Failed;

        // #3096 — null means pay-per-class, not a failure. Resolved from this same scope so its own
        // handler shares this call's DbContext rather than the circuit's (ADR-0014).
        var membershipId = await sp.GetRequiredService<FlowOS.Web.Booking.UsableMembershipLookup>()
            .FindForAsync(tenantId, crmClientId.Value, slotId, cancellationToken).ConfigureAwait(false);

        // #3257 — per-discipline free-trial eligibility (Feature A). Resolved from this same scope so its
        // reads share this call's DbContext (ADR-0014). A returning student in the discipline books normally;
        // a newcomer to a priced class's discipline under a Free-mode policy is booked as a trial (IsTrial +
        // TrialClassClaimed).
        // #5569 — this used to read "this in-app path never charges, so the trial simply carries the
        // marker". It does charge now, so the trial is a real exemption from the checkout below and is
        // applied there, in the same words BookingPage.razor uses: a FREE trial owes nothing, a DISCOUNTED
        // one owes the discounted price like any other priced booking.
        var trial = await sp.GetRequiredService<FlowOS.Web.Booking.TrialEligibilityLookup>()
            .ResolveAsync(tenantId, crmClientId.Value, slotId, detail.Discipline, detail.PriceKopecks, detail.EventType, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            // Booking ≠ payment: the booking is created regardless of pay-timing (presence = the act).
            // #5569 — still true, and not what that bug was: the booking's creation ignores the timing,
            // but what happens AFTER it no longer does. The answer is read below, once the seat is held.
            var created = await sp.GetRequiredService<CreateBookingHandler>().HandleAsync(
                // #3006 — actor-to-actor. InstructorActorId is null for an unassigned or unlinked
                // instructor (DEC-032), and null is nobody, so it refuses no one.
                new CreateBookingCommand(tenantId, new ClientId(crmClientId.Value), new SlotId(slotId), detail.Capacity, TenantSuspended: false,
                    BookerIsSlotInstructor: detail.InstructorActorId == actor.Value,
                    // #3067 — this path is where a past class was actually bookable: GetEventDetailQuery
                    // returns a slot on existence alone (no status, no time filter), and nothing between
                    // here and the aggregate consulted the clock. The booking was created AND confirmed.
                    SlotStartUtc: detail.StartUtc,
                    // #4343 — same shape as SlotStartUtc above, the STATUS half of IsBookableAt: this path
                    // asked nothing, so a Cancelled or Draft slot was offered «Записатися» and confirmed.
                    SlotStatusIsBookingOpen: detail.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen),
                    SlotIsConfidential: detail.Confidential,
                    BookedThrough: FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough.App,
                    MembershipId: membershipId,
                    TrialRequested: trial.TrialApplies,
                    SlotIsRegularClass: FlowOS.Web.Booking.TrialEligibilityLookup.IsRegularClass(detail.EventType),
                    HasPriorConfirmedBookingInDiscipline: trial.HasPriorInDiscipline,
                    TrialIsDiscounted: trial.IsDiscounted,
                    SlotFormat: AttendanceModeDefaults.Parse(detail.Format),
                    // A hybrid class asks; a class that does not offer a choice takes none (the domain fixes it), and a door that sent nothing books the hall.
                    AttendanceMode: AttendanceModeDefaults.Parse(detail.Format) == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid
                        ? attendanceMode ?? AttendanceMode.InPerson
                        : null)
                { Author = BookingAuthor.Person },
                cancellationToken).ConfigureAwait(false);

            // The booking.confirmed notification USED to be requested here, by hand, in a try/catch
            // that swallowed its own failure (#1965). It now rides the event: Booking.Create raises
            // BookingCreated, the outbox records it in this very transaction, and
            // BookingConfirmedNotificationHandler requests the notification off the log (ADR-0015,
            // #2550).
            //
            // That is not a tidier arrangement of the same thing — it changes what is true. The old
            // call could lose the notification silently: if the process died between the booking's
            // commit and this line, the student was booked and never told, and nothing anywhere
            // recorded that a message was owed. The event is committed WITH the booking, so the debt
            // now outlives the crash.
            //
            // #3675 — BookingConfirmed also drives OrderOnBookingConfirmedHandler (#3478), which provisions
            // the Order whose OutstandingKopecks is what BookingPaymentState.OwesPayment reads. Left to the
            // background OutboxDrainWorker (5s idle poll), the page that just booked reloads via LoadAsync
            // BEFORE that drain runs — the order does not exist yet, HasOutstandingDebt reads false, and the
            // «Оплатити» key does not render, even though real money is owed. A page reload minutes later
            // works only because the worker has since caught up. Draining once, inline, closes that window:
            // by the time this call returns, LoadAsync's read of the order is current. Best-effort — a
            // drain failure must not turn a successful booking into a reported failure, and the background
            // worker still owns eventual delivery for whatever this call does not reach.
            //
            // DrainAsync's batch is GLOBAL (every unhandled row across every tenant, oldest first), not
            // scoped to this booking or this tenant — a single «Записатися» click can end up paying for up
            // to 100 other tenants' events. Cheap today because every registered IOutboxEventHandler here
            // only writes to the DB (BookingConfirmedNotificationHandler etc. request a notification row;
            // EmailNotificationDispatchWorker is the separate background worker that actually calls SMTP) —
            // but that stops being true the moment any handler makes a network call, and this call site
            // would then be paying for it inside a user's click on every tenant's behalf. No handler
            // registered today does that; if one ever does, this inline drain needs to become scoped or go.
            // 100 is not "enough headroom for one booking" — it's the SAME BatchSize OutboxDrainWorker
            // itself uses (kept identical rather than picking a second number to justify), so this call
            // closes the window for whatever backlog was already in queue, up to a full worker tick's worth;
            // a backlog longer than that is not fully closed by this call and waits for the worker regardless.
            await DrainOutboxNowAsync(sp, slotId, cancellationToken).ConfigureAwait(false);

            // #5569 — `timing` is read HERE, after the seat is held, and this is the whole of that fix:
            // the parameter reached this method and was never read on any line, so «Оплатити зараз» and
            // «Оплатити пізніше» did exactly the same thing, and a `Required` policy was not consulted at
            // all on a door every signed-in student can reach.
            //
            // Two exemptions first, in BookingPage.ConfirmAsync's own words so the doors cannot drift: a
            // membership-drawn booking and a claimed FREE trial owe nothing, so no answer to the pay
            // question can put them in front of a provider. Otherwise the STUDIO's policy decides rather
            // than the picker — Required is prepay whatever was chosen (the booking step does not offer
            // «пізніше» under it; this is the guard behind that withheld key), Choice honours «зараз»
            // only, and StudioOnly has nothing to charge with.
            //
            // Deliberately NOT here: releasing a seat whose checkout is never completed. The public door
            // holds the seat exactly the same way (book-then-pay), and that gap is #2951 / #5566 — this
            // change must not quietly grow a second answer to it on one door only.
            var owesNothing = membershipId is not null || (trial.TrialApplies && !trial.IsDiscounted);
            return await OutcomeAfterBookingAsync(sp, detail, tenantId, slotId, new BookingId(created.Id), timing, owesNothing, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return RegisterOutcome.Failed;
        }
    }

    private static async Task<int> HallBookedAsync(IServiceProvider sp, EventDetailDto detail, Guid slotId, CancellationToken cancellationToken)
    {
        if (AttendanceModeDefaults.Parse(detail.Format) != FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid)
            return 0;

        var id = new SlotId(slotId);
        var counts = await sp.GetRequiredService<IBookingRepository>()
            .CountConfirmedInPersonForSlotsAsync([id], cancellationToken).ConfigureAwait(false);
        return counts.GetValueOrDefault(id);
    }

    private static async Task<RegisterOutcome> RegisterOnActorRouteAsync(
        IServiceProvider sp, Guid slotId, TenantId tenantId, PlatformActorId actor, EventDetailDto detail, BookingPayTiming timing, AttendanceMode? attendanceMode,
        CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindAsync(new ScheduleSlotId(slotId), tenantId, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return RegisterOutcome.NotFound;

        VenuelessBookingDto booking;
        try
        {
            booking = await sp.GetRequiredService<ActorSlotBooker>()
                .BookAsync(slot, actor, BookingAuthor.Person, bookerIsSlotInstructor: detail.InstructorActorId == actor.Value, attendanceMode, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return RegisterOutcome.Failed;
        }

        // #11737 — a class in a hall owes its price too: without the drain the sheet reloads before the order exists and shows no «Оплатити» (#3675).
        await DrainOutboxNowAsync(sp, slotId, cancellationToken).ConfigureAwait(false);
        // #11744 — «зараз» is owed its checkout here too. No studio membership and no trial on this route, so the class's price is what is owed —
        // unless the student booked on the teacher's own abonement (#12666), which owes nothing.
        return await OutcomeAfterBookingAsync(sp, detail, tenantId, slotId, new BookingId(booking.Id), timing, owesNothing: booking.TeacherMembershipId is not null, cancellationToken).ConfigureAwait(false);
    }

    // The one decision of both booking routes. It runs AFTER the booking has committed, so it is wrapped for the same
    // reason the inline drain is: a failure here must not turn a successful booking into a
    // reported failure. Without the catch, `SlotOwner.ToSubject()`'s own
    // `scheduling.slot_owner_kind_unmapped` throw — or any InvalidOperationException out of the two
    // payments reads — would be caught by this method's outer handler and answered `Failed` on a
    // seat the student now holds. They would re-tap, `Booking.Confirm` would refuse with
    // `booking.duplicate_active_booking`, and the same `Failed` would come back for good.
    // Degrading to `Booked` loses the checkout, which the «Оплатити» dock key still offers; the
    // alternative loses the truth about the booking, which nothing on the page can recover.
    private static async Task<RegisterOutcome> OutcomeAfterBookingAsync(
        IServiceProvider sp, EventDetailDto detail, TenantId tenantId, Guid slotId, BookingId bookingId, BookingPayTiming timing, bool owesNothing, CancellationToken cancellationToken)
    {
        try
        {
            var payFlow = owesNothing
                ? BookingPayFlow.StudioOnly
                : await ResolvePayFlowAsync(sp, detail, tenantId, cancellationToken).ConfigureAwait(false);

            var paymentDue = payFlow == BookingPayFlow.OnlineRequired
                || (payFlow == BookingPayFlow.Choice && timing == BookingPayTiming.PayNow);

            // #8370 — a seat that owes money and is not sent to a checkout is settled at the studio: the owner's roster says «на місці» beside «не оплачено».
            if (!paymentDue && !owesNothing)
                await sp.GetRequiredService<ChooseBookingPayAtStudioHandler>()
                    .HandleAsync(new ChooseBookingPayAtStudioCommand(bookingId, new SlotId(slotId)), cancellationToken).ConfigureAwait(false);

            return paymentDue ? RegisterOutcome.BookedPaymentDue : RegisterOutcome.Booked;
        }
        catch (Exception ex)
        {
            sp.GetRequiredService<ILogger<EventDetailClient>>().LogWarning(
                ex, "Resolving the pay flow after booking slot {SlotId} failed; reported as booked with no checkout.", slotId);
            return RegisterOutcome.Booked;
        }
    }

    // #11744 — a practitioner's class in this hall takes no studio membership (design note §9 Q3) and no studio trial: the actor route would book without them, so none is offered.
    private static async Task<bool> IsActorClassInHallAsync(IServiceProvider sp, Guid slotId, CancellationToken cancellationToken)
    {
        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        return detail is not null && sp.GetRequiredService<ActorSlotBooker>().IsActorRouteInHall(detail.Owner, detail.TenantId, detail.Confidential);
    }

    // The inline half of #3675, shared by both booking routes. Best-effort: a drain failure never turns a committed booking into a reported failure.
    private static async Task DrainOutboxNowAsync(IServiceProvider sp, Guid slotId, CancellationToken cancellationToken)
    {
        if (sp.GetService<OutboxDrainer>() is not { } drainer)
            return;

        try
        {
            await drainer.DrainAsync(100, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Not rethrown on purpose: the background worker still owns eventual delivery; this is only the inline courtesy that closes the reload race.
            sp.GetRequiredService<ILogger<EventDetailClient>>().LogWarning(
                ex, "Inline outbox drain after booking on slot {SlotId} failed; the background worker will retry.", slotId);
        }
    }

    // #5894 — both callers resolve the client BEFORE their own try, so a CRM refusal (crm.client_email_invalid
    // for every phone-keyed account, on prod) escaped as an unhandled exception and killed the circuit. A
    // refusal now answers Failed like every other refused booking, and says which code it was.
    private static async Task<FlowOS.Modules.CRM.Domain.ValueObjects.ClientId?> TryResolveClientAsync(
        IServiceProvider sp, TenantId tenantId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        try
        {
            var command = await sp.GetRequiredService<FlowOS.Web.Booking.ILinkedClientCommandLookup>()
                .ForAsync(tenantId, actor, ClientOrigin.Booking, cancellationToken).ConfigureAwait(false);
            return await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
                .HandleAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            sp.GetRequiredService<ILogger<EventDetailClient>>().LogWarning(
                ex, "Resolving the CRM client for actor {ActorId} in tenant {TenantId} was refused: {ErrorCode}",
                actor.Value, tenantId.Value, ex.Message);
            return null;
        }
    }

    public async Task<RegisterOutcome> JoinWaitlistAsync(
        Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return RegisterOutcome.NotFound;

        var tenantId = RequireTenantId(detail);

        // #7480 / DEC-282 (#8781) — a practitioner's class in this studio's hall is queued for as the person's own actor under the hall's tenant,
        // never as a studio Client: no CRM record is minted for them and the host sees a number (D27-G2). Flag off, it is queued as before.
        var actorRoute = sp.GetRequiredService<ActorSlotBooker>().IsActorRouteInHall(detail.Owner, detail.TenantId, detail.Confidential);

        // #3745 — the launch gate: joining a waitlist is a commitment the studio makes to a person, the
        // same class of thing #3671/#3672/#3684/#3655 are still not ready to honour before 28.08.
        var bookingOpen = await sp.GetRequiredService<ITenantStatusQuery>()
            .IsBookingOpenAsync(tenantId, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        if (!bookingOpen)
            return RegisterOutcome.BookingNotOpen;

        BookingSubject subject;
        if (actorRoute)
            subject = BookingSubject.OfActor(actor);
        else if (await TryResolveClientAsync(sp, tenantId, actor, cancellationToken).ConfigureAwait(false) is { } crmClientId)
            subject = BookingSubject.OfClient(new ClientId(crmClientId.Value));
        else
            return RegisterOutcome.Failed;

        try
        {
            await sp.GetRequiredService<JoinWaitlistHandler>().HandleAsync(
                new JoinWaitlistCommand(tenantId, subject, new SlotId(slotId), detail.Capacity, detail.StartUtc,
                    // #4350 — same expression as RegisterAsync's SlotStatusIsBookingOpen above: this path
                    // asked nothing either, so a Cancelled or Draft slot's waitlist accepted entries silently.
                    SlotStatusIsBookingOpen: detail.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen),
                    // #6379 — same actor-to-actor comparison as RegisterAsync's BookerIsSlotInstructor above:
                    // this path resolved and passed nothing, so a class's own instructor could queue for (and
                    // be promoted into) their own full class with no domain-level refusal at all.
                    BookerIsSlotInstructor: detail.InstructorActorId == actor.Value,
                    // #6767 — an individual session has one seat and no queue. Resolved from the aggregate's own
                    // event type via the detail already loaded, never from the caller.
                    SlotIsIndividual: detail.EventType == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleEventType.Individual)),
                cancellationToken).ConfigureAwait(false);
            return RegisterOutcome.Waitlisted;
        }
        catch (InvalidOperationException)
        {
            return RegisterOutcome.Failed;
        }
    }

    public async Task<MyParticipantView?> GetMyParticipantAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var hero = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Profile.IProfileHeroClient>()
            .GetStudentHeroAsync(actor, cancellationToken).ConfigureAwait(false);
        return hero is null || string.IsNullOrWhiteSpace(hero.DisplayName) ? null : new MyParticipantView(hero.DisplayName, hero.AvatarRef);
    }

    public async Task<FlowOS.Web.Booking.StudentQueuedEntryDto?> GetMyQueueEntryAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var queued = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.IStudentWaitlistClient>()
            .GetQueuedAsync(actor, cancellationToken).ConfigureAwait(false);
        return queued.FirstOrDefault(e => e.SlotId == slotId);
    }

    public async Task<FlowOS.Web.Booking.StudentSeatOfferDto?> GetMyOfferAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.IStudentWaitlistClient>()
            .GetOfferAsync(actor, slotId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> AcceptMyOfferAsync(Guid slotId, Guid entryId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.IStudentWaitlistClient>()
            .AcceptOfferAsync(actor, slotId, entryId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> DeclineMyOfferAsync(Guid slotId, Guid entryId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.IStudentWaitlistClient>()
            .DeclineOfferAsync(actor, slotId, entryId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> LeaveMyQueueAsync(Guid entryId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.IStudentWaitlistClient>()
            .LeaveAsync(actor, entryId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return null;

        // #11737 — a class in a rented hall carries the hall's tenant and is booked as the person's own actor (#7480), so the tenant does not say how the booking is keyed.
        return (await FindMyBookingAsync(sp, detail, slotId, actor, cancellationToken).ConfigureAwait(false))?.Id.Value;
    }

    public async Task<bool> IsMyBookingMovedLateAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        return detail is not null
            && await FindMyBookingAsync(sp, detail, slotId, actor, cancellationToken).ConfigureAwait(false) is { MovedAfterCancellationDeadline: true };
    }

    public async Task<bool> IsMyBookingActorKeyedAsync(Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var own = await scope.ServiceProvider.GetRequiredService<IBookingRepository>()
            .FindByActorSubjectAsync(actor, cancellationToken).ConfigureAwait(false);
        return own.Any(b => b.Id.Value == bookingId);
    }

    public async Task<AttendanceMode?> GetMyAttendanceModeAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null || AttendanceModeDefaults.Parse(detail.Format) != FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid)
            return null;

        return (await FindMyBookingAsync(sp, detail, slotId, actor, cancellationToken).ConfigureAwait(false))?.AttendanceMode;
    }

    public async Task<FlowOS.Modules.Attendance.Application.Queries.StudentMark> GetMyMarkAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null)
            return FlowOS.Modules.Attendance.Application.Queries.StudentMark.NotYet;

        return await sp.GetRequiredService<FlowOS.Modules.Attendance.Application.Queries.GetStudentMarkOnSlotQueryHandler>().HandleAsync(
            new FlowOS.Modules.Attendance.Application.Queries.GetStudentMarkOnSlotQuery(
                new FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId(slotId),
                detail.TenantId is { } tenant ? new TenantId(tenant) : null,
                FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef.From(actor)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<AttendanceChangeOutcome> ChangeMyAttendanceModeAsync(Guid slotId, PlatformActorId actor, AttendanceMode mode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null)
            return AttendanceChangeOutcome.Failed;

        var booking = await FindMyBookingAsync(sp, detail, slotId, actor, cancellationToken).ConfigureAwait(false);
        if (booking is null)
            return AttendanceChangeOutcome.Failed;

        try
        {
            await sp.GetRequiredService<ChangeAttendanceModeHandler>().HandleAsync(
                new ChangeAttendanceModeCommand(
                    detail.TenantId is { } tenant ? new TenantId(tenant) : null, booking.Id, new SlotId(slotId), mode,
                    AttendanceModeDefaults.Parse(detail.Format), detail.Capacity, detail.StartUtc),
                cancellationToken).ConfigureAwait(false);
            return AttendanceChangeOutcome.Changed;
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message switch
            {
                "booking.class_is_full" => AttendanceChangeOutcome.HallFull,
                "booking.attendance_mode_change_after_start" => AttendanceChangeOutcome.ClassStarted,
                _ => AttendanceChangeOutcome.Failed,
            };
        }
    }

    // The viewer's confirmed booking of the slot, whichever way it was made: as their own actor (a class with no studio, or a practitioner's in a hall) or as the
    // studio's client resolved from them.
    private static async Task<FlowOS.Modules.Booking.Domain.Entities.Booking?> FindMyBookingAsync(IServiceProvider sp, EventDetailDto detail, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var repository = sp.GetRequiredService<IBookingRepository>();
        var slot = new SlotId(slotId);

        var own = await repository.FindByActorSubjectAsync(actor, cancellationToken).ConfigureAwait(false);
        if (own.FirstOrDefault(b => b.SlotId == slot && b.Status == BookingStatus.Confirmed) is { } byActor)
            return byActor;

        if (detail.TenantId is not { } tenantGuid)
            return null;

        var tenantId = new TenantId(tenantGuid);
        var client = await sp.GetRequiredService<IClientRepository>().FindByLinkedActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return null;

        var bookings = await repository.GetByClientAsync(tenantId, new ClientId(client.Id.Value), 0, 200, cancellationToken).ConfigureAwait(false);
        return bookings.FirstOrDefault(b => b.SlotId == slot && b.Status == BookingStatus.Confirmed);
    }

    public async Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var tenantId = await ResolveTenantIdAsync(sp, slotId, cancellationToken).ConfigureAwait(false);
        if (tenantId is null)
            return (false, false);

        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenantId.Value, actor, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return (false, false);

        var bookings = await sp.GetRequiredService<IBookingRepository>()
            .GetByClientAsync(tenantId.Value, new ClientId(client.Id.Value), 0, 200, cancellationToken)
            .ConfigureAwait(false);

        var booking = bookings.FirstOrDefault(b =>
            b.Id.Value == bookingId && b.SlotId == new SlotId(slotId)
            && b.Status == BookingStatus.Confirmed && b.IsTrial);
        return booking is null ? (false, false) : (true, booking.IsDiscountedTrial);
    }

    private static async Task<TenantId?> ResolveTenantIdAsync(IServiceProvider sp, Guid slotId, CancellationToken cancellationToken)
    {
        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        // A slot with no studio has no tenant: answered as "none" (every caller already treats that as nothing to read), not thrown (#7479).
        return detail?.TenantId is { } tenant ? new TenantId(tenant) : null;
    }

    public async Task<LeaderReplacedOffer?> GetLeaderReplacedOfferAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (await ResolveTenantIdAsync(sp, slotId, cancellationToken).ConfigureAwait(false) is not { } tenant)
            return null;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindAsync(new ScheduleSlotId(slotId), tenant, cancellationToken).ConfigureAwait(false);
        if (slot is not { LeaderReplacedAtUtc: { } replacedAt, InstructorId: { } leaderId, TimeRange: { } range } || range.StartUtc <= sp.GetRequiredService<TimeProvider>().GetUtcNow())
            return null;

        var booking = await sp.GetRequiredService<IBookingRepository>().FindAsync(new BookingId(bookingId), tenant, cancellationToken).ConfigureAwait(false);
        if (booking is not { Status: BookingStatus.Confirmed } || booking.RequestedAtUtc >= replacedAt)
            return null;

        var names = await sp.GetRequiredService<IStudioInstructorRepository>()
            .GetByIdsAsync(slot.OriginalLeaderId is { } original ? [leaderId, original] : [leaderId], cancellationToken).ConfigureAwait(false);
        var leader = names.FirstOrDefault(i => i.Id == leaderId)?.DisplayName;
        if (string.IsNullOrWhiteSpace(leader))
            return null;

        return new LeaderReplacedOffer(leader, slot.OriginalLeaderId is { } originalId ? names.FirstOrDefault(i => i.Id == originalId)?.DisplayName : null);
    }

    public async Task<CancelOutcome> CancelBecauseLeaderReplacedAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (await ResolveTenantIdAsync(sp, slotId, cancellationToken).ConfigureAwait(false) is not { } tenant)
            return CancelOutcome.Failed;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindAsync(new ScheduleSlotId(slotId), tenant, cancellationToken).ConfigureAwait(false);
        if (slot is not { TimeRange: { } range })
            return CancelOutcome.Failed;

        try
        {
            await sp.GetRequiredService<CancelBookingLeaderReplacedHandler>().HandleAsync(
                new CancelBookingLeaderReplacedCommand(tenant, new BookingId(bookingId), range.StartUtc, slot.LeaderReplacedAtUtc), cancellationToken).ConfigureAwait(false);
            return CancelOutcome.Cancelled;
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.class_already_started")
        {
            return CancelOutcome.ClassStarted;
        }
        catch (InvalidOperationException)
        {
            return CancelOutcome.Failed;
        }
    }

    public async Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return CancelOutcome.Failed;

        var cancellationWindow = await OwnerCancellationWindowAsync(sp, detail, null, cancellationToken).ConfigureAwait(false);

        try
        {
            if (detail.TenantId is null)
            {
                var keptPayment = await sp.GetRequiredService<CancelOwnVenuelessBookingHandler>().HandleAsync(
                    new CancelOwnVenuelessBookingCommand(
                        new BookingId(bookingId), new SlotId(slotId), detail.StartUtc, cancellationWindow, reasonCode,
                        AllowAfterWindowWithoutRefund: true),
                    cancellationToken).ConfigureAwait(false);
                return keptPayment ? CancelOutcome.CancelledWithoutRefund : CancelOutcome.Cancelled;
            }

            var cancelled = await sp.GetRequiredService<CancelBookingHandler>().HandleAsync(
                new CancelBookingCommand(
                    RequireTenantId(detail),
                    new BookingId(bookingId),
                    detail.StartUtc,
                    cancellationWindow,
                    reasonCode,
                    AllowAfterWindowWithoutRefund: true),
                cancellationToken).ConfigureAwait(false);
            return cancelled.CancelledWithoutRefund
                ? CancelOutcome.CancelledWithoutRefund
                : CancelOutcome.Cancelled;
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.class_already_started")
        {
            return CancelOutcome.ClassStarted;
        }
        catch (InvalidOperationException)
        {
            return CancelOutcome.Failed;
        }
    }

    // #5569 — the one place this decision is made in this client, asked by three callers: the pay-key's
    // BookingPaymentState (#3402), the booking step's timing options, and RegisterAsync's own decision
    // whether the student's «зараз» is owed a checkout. Same flow resolution BookingPage.razor uses
    // (#2950/#2981) — the studio's payment-timing policy, whether the class is priced, and whether an
    // online provider can actually charge.
    //
    // #4544 — the timing policy is the VENUE's (which desk the money may be handed over at); the rail
    // is the OWNER's (DEC-094 rules 1 and 6). BookingPage resolves the same pair the same way, and
    // must: the two surfaces answering "can this class be paid online" differently is #3402's whole
    // reason for sharing this read.
    private static async Task<BookingPayFlow> ResolvePayFlowAsync(
        IServiceProvider sp, EventDetailDto detail, TenantId tenantId, CancellationToken cancellationToken, bool resumesAStartedCheckout = false)
    {
        var paymentsClient = sp.GetRequiredService<IPaymentProviderConnectionsClient>();
        var policy = await paymentsClient.GetEffectivePaymentTimingPolicyAsync(tenantId.Value, detail.Owner.PractitionerActorId(), cancellationToken).ConfigureAwait(false);
        var connections = await paymentsClient.GetConnectionsAsync(detail.Owner.ToSubject(), cancellationToken).ConfigureAwait(false);
        // #5581 — shared with BookingPage.razor and CreateSlotPage.razor via
        // BookingPaymentFlowResolver.AnyConnectedRailCanCharge, so this can no longer drift the way it
        // did at #5569 (LiqPay-only, left behind when Monobank was wired in at #5014).
        var onlineProviderConnected = BookingPaymentFlowResolver.AnyConnectedRailCanCharge(connections);
        // D52-X66b (#12216) — the owner's online-payment limit for the month, used up: a choice drops online, a required prepayment stays.
        // A checkout already started on this booking is not a new online payment (the quota lets its resume through), so it keeps its key.
        var onlineLimitReached = !resumesAStartedCheckout
            && await paymentsClient.IsOnlineLimitReachedAsync(detail.Owner.ToSubject(), cancellationToken).ConfigureAwait(false);
        return BookingPaymentFlowResolver.Resolve(policy, detail.PriceKopecks is > 0, onlineProviderConnected, onlineLimitReached);
    }

    // D52-X66b (#12216) — a class whose venue requires prepayment leaves its payer no on-site way, so its online payment is not refused at the limit.
    private static async Task<bool> PayerMayPayOnSiteAsync(IServiceProvider sp, EventDetailDto detail, TenantId tenantId, CancellationToken cancellationToken) =>
        await sp.GetRequiredService<IPaymentProviderConnectionsClient>()
            .GetEffectivePaymentTimingPolicyAsync(tenantId.Value, detail.Owner.PractitionerActorId(), cancellationToken).ConfigureAwait(false)
        != PaymentTimingPolicy.Required;

    public async Task<bool> IsDemoSpaceAsync(Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null)
            return false;

        var connections = await sp.GetRequiredService<IPaymentProviderConnectionsClient>()
            .GetConnectionsAsync(detail.Owner.ToSubject(), cancellationToken).ConfigureAwait(false);
        return connections.Any(c => c.Status == "Connected" && c.IsDemoPlaceholder);
    }

    public async Task<BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        // A slot that does not exist charges nobody; the caller's next act is a booking attempt that will
        // answer NotFound on its own, so this must not be the surface that reports it.
        if (detail is null)
            return BookingPayFlow.StudioOnly;

        return await ResolvePayFlowAsync(sp, detail, RequireTenantId(detail), cancellationToken).ConfigureAwait(false);
    }

    // #5880 — the two amount decisions of the pay path, pure so they can be pinned without a provider.
    // What is owed is the order's outstanding balance; the slot's list price is only the fallback for an
    // order that does not exist yet (outstanding unknown), where it is the one figure available.
    // Only a NULL balance means "no order"; a settled (0) or over-settled (negative) one owes nothing, and
    // reading it as unknown would show the list price on an order that has already been paid.
    public static long OwedKopecks(PaymentStatusView status, long listPriceKopecks) =>
        status.OutstandingKopecks is { } outstanding ? Math.Max(outstanding, 0) : listPriceKopecks;

    // Null means "do not open a checkout yet": a discounted trial whose order has not been provisioned
    // cannot be priced from the list price without charging the full class fee for a discounted claim.
    public static long? ChargeKopecks(PaymentStatusView existing, bool isDiscountedTrial, long listPriceKopecks) =>
        existing.OutstandingKopecks is null && isDiscountedTrial ? null : OwedKopecks(existing, listPriceKopecks);

    public async Task<BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null)
            return null;

        // #7479 — a class with no studio has no order to read here: money for it does not run through a studio's payments, so the page draws no payment state.
        if (detail.TenantId is null)
            return null;

        var tenantId = RequireTenantId(detail);

        var status = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenantId, BookingPaymentOrderId.For(bookingId)), cancellationToken)
            .ConfigureAwait(false);

        var flow = await ResolvePayFlowAsync(sp, detail, tenantId, cancellationToken, resumesAStartedCheckout: status.CanResumeCheckout).ConfigureAwait(false);

        // #5745 — a membership-drawn seat gets the Membership mark without a second, possibly
        // disagreeing opinion from Payments, exactly as BookingPaymentMarkClient.GetManyAsync (the
        // card's own read) already does; everything else resolves the same four-state mapping.
        var booking = await sp.GetRequiredService<IBookingRepository>()
            .FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
        var mark = booking?.MembershipId is not null
            ? BookingPaymentMark.Membership
            : BookingPaymentMarkClient.Resolve(status);

        // #5880 — what the payer is asked to pay is what the ORDER says is owed, not the slot's list price:
        // a discounted-trial order owes the trial price, and the prompt read the slot's 500 while the order
        // said 300. No order yet (outstanding unknown) keeps the list price — the only figure there is.
        // The key is offered only where InitiateBookingPaymentAsync would open a checkout — a discounted trial
        // whose order is not provisioned yet would refuse there, and an offered key that refuses is worse than none.
        var canPay = status.CanPay
            && ChargeKopecks(status, booking?.IsDiscountedTrial ?? false, detail.PriceKopecks ?? 0) is not null;
        // DEC-260 D23-K7 — «На місці» offers a way only while the space takes cash or has a terminal connected.
        // #11745 / D52-X48 — a teacher's cash is her own word (not set = accepted); the hall's «no cash» does not bind her.
        var onSiteAvailable = detail.Owner.PractitionerActorId() is { } teacher
            ? (await sp.GetRequiredService<GetPractitionerPaymentPolicyQueryHandler>()
                .HandleAsync(new GetPractitionerPaymentPolicyQuery(new PlatformActorId(teacher)), cancellationToken).ConfigureAwait(false)).CashAccepted ?? true
            : (await sp.GetRequiredService<GetTenantPaymentSettingsQueryHandler>()
                .HandleAsync(new GetTenantPaymentSettingsQuery(tenantId), cancellationToken).ConfigureAwait(false)).CashAccepted;
        if (!onSiteAvailable)
        {
            var connections = await sp.GetRequiredService<IPaymentProviderConnectionRepository>()
                .GetByOwnerAsync(detail.Owner.ToPayee(), cancellationToken).ConfigureAwait(false);
            onSiteAvailable = connections.Any(x => x.Status == PaymentProviderConnectionStatus.Connected && !x.Provider.IsOnline());
        }

        // #11046 — the online acquirers the owner has connected: two of them make the pay step a choice (board PayTwoOnline).
        var onlineProviders = await sp.GetRequiredService<GenerateOnlineCheckoutHandler>()
            .ConnectedOnlineProvidersAsync(detail.Owner.ToPayee(), cancellationToken).ConfigureAwait(false);
        // An abandoned checkout that can be resumed comes back whichever acquirer the payer now picks (the provider-facing reference is unique per booking), so no choice is offered beside it:
        // the sheet shows the one acquirer that checkout is on, and the checkout is asked with no choice.
        if (status.CanResumeCheckout && status.AttemptProvider is { } attemptProvider)
            onlineProviders = [attemptProvider];

        return new BookingPaymentState(flow, OwedKopecks(status, detail.PriceKopecks ?? 0), canPay, status.HasOutstandingDebt, mark, status.OrderAmountDueKopecks, status.PayByUtc, onSiteAvailable, onlineProviders);
    }

    public Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
        Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
        string returnUrl, CancellationToken cancellationToken)
        => InitiateBookingPaymentAsync(slotId, bookingId, actor, callbackUrl, monobankWebHookUrl, returnUrl, provider: null, cancellationToken);

    public async Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
        Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl,
        string returnUrl, PaymentProvider? provider, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null || detail.PriceKopecks is not > 0)
            return null;

        var tenantId = RequireTenantId(detail);

        // #3637 — the caller's `bookingId` decides which order this checkout is FOR, and the handlers below
        // authorize on (tenant, orderId) alone, so this is the only place the actor is tied to the booking.
        // It mattered less before resume existed: an id that wasn't yours had no payment row, so the money
        // gate refused it on its way past. Resume inverts that — a booking with an abandoned checkout is
        // precisely the one that DOES have a row — and the refusal would become a signed checkout carrying
        // another student's class title and amount. Ownership is asserted here rather than trusted from the
        // two current call sites, both of which happen to derive the id from GetMyBookingIdAsync: a contract
        // that holds only while every caller remembers it is not a contract.
        // #11737 — a booking made as the actor (a practitioner's class in this hall) has no studio client: the actor is the payer and, as on the order provisioned at
        // confirmation, nobody is named (#7480). The same three facts are asked of it as of a client's booking.
        var ownByActor = (await sp.GetRequiredService<IBookingRepository>().FindByActorSubjectAsync(actor, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(b => b.Id.Value == bookingId && b.TenantIdOrNull == tenantId && b.SlotId == new SlotId(slotId) && b.Status == BookingStatus.Confirmed);
        if (ownByActor is not null)
        {
            return await OpenCheckoutAsync(
                sp, detail, tenantId, ownByActor,
                payer: async () => (
                    await sp.GetRequiredService<IPaymentPayerResolver>().ResolveFromActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false),
                    null),
                callbackUrl, monobankWebHookUrl, returnUrl, cancellationToken, provider).ConfigureAwait(false);
        }

        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return null;

        var myBookings = await sp.GetRequiredService<IBookingRepository>()
            .GetByClientAsync(tenantId, new ClientId(client.Id.Value), 0, 200, cancellationToken).ConfigureAwait(false);
        var booking = myBookings.FirstOrDefault(b => b.Id.Value == bookingId && b.SlotId == new SlotId(slotId) && b.Status == BookingStatus.Confirmed);
        if (booking is null)
            return null;

        return await OpenCheckoutAsync(
            sp, detail, tenantId, booking,
            // #4638 — through the shared policy, not a raw actor id: this must agree with whatever
            // OrderOnBookingConfirmedHandler resolved for the same person when it provisioned this order.
            payer: async () => (
                await sp.GetRequiredService<IPaymentPayerResolver>().ResolveFromActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false),
                // #5389 — the paying client's own name, so PaymentDetail's hero shows who booked instead of the
                // generic ClientFallback label. `client` was already fetched above for ownership authorization;
                // reusing it costs nothing here and keeps this in step with the host-manual paths (RecordOfflinePaymentCommand
                // et al.), which all thread the same FirstName/LastName join.
                $"{client.FirstName} {client.LastName}".Trim()),
            callbackUrl, monobankWebHookUrl, returnUrl, cancellationToken, provider).ConfigureAwait(false);
    }

    // #9365 — a guest with no account pays by the same checkout. The booking is theirs by the personal link's token alone, so the token
    // is what this asks for and the booking it names is the only one it can open; the payer is the unlinked CRM client the guest branch
    // made — the identity OrderOnBookingConfirmedHandler provisioned the order under (DEC-396).
    public async Task<OnlineCheckoutResult?> InitiateGuestBookingPaymentAsync(
        string token, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var link = await sp.GetRequiredService<GetBookingByPersonalLinkHandler>()
            .HandleAsync(new GetBookingByPersonalLinkQuery(token), cancellationToken).ConfigureAwait(false);
        if (link is null || link.IsCancelled)
            return null;
        var slotId = link.SlotId.Value;
        var bookingId = link.BookingId.Value;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null || detail.PriceKopecks is not > 0)
            return null;

        var tenantId = RequireTenantId(detail);

        var booking = await sp.GetRequiredService<IBookingRepository>()
            .FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
        if (booking is null || booking.SlotId != new SlotId(slotId) || booking.Status != BookingStatus.Confirmed)
            return null;

        return await OpenCheckoutAsync(
            sp, detail, tenantId, booking,
            payer: async () =>
            {
                var payerClientId = await sp.GetRequiredService<IPaymentPayerResolver>()
                    .ResolveFromCrmClientAsync(tenantId, booking.ClientId.Value, cancellationToken).ConfigureAwait(false);
                var client = await sp.GetRequiredService<IClientRepository>()
                    .FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(booking.ClientId.Value), tenantId, cancellationToken).ConfigureAwait(false);
                return (payerClientId, client is null ? null : $"{client.FirstName} {client.LastName}".Trim());
            },
            callbackUrl, monobankWebHookUrl, returnUrl, cancellationToken, provider: null).ConfigureAwait(false);
    }

    private async Task<OnlineCheckoutResult?> OpenCheckoutAsync(
        IServiceProvider sp, EventDetailDto detail, TenantId tenantId, FlowOS.Modules.Booking.Domain.Entities.Booking booking,
        Func<Task<(PaymentClientId PayerClientId, string? DisplayName)>> payer, string callbackUrl, string monobankWebHookUrl, string returnUrl,
        CancellationToken cancellationToken, PaymentProvider? provider = null)
    {
        var orderId = BookingPaymentOrderId.For(booking.Id.Value);

        // The belt to NeedsPayment's suspenders, asking the same member so the two cannot drift: a key that
        // is offered and then refuses is worse than one that was never offered. What it must NOT do is
        // refuse because the ORDER carries settlement rows — after a reschedule it always does, and every
        // one of them belongs to the previous booking's key (#3443).
        var existing = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenantId, orderId), cancellationToken).ConfigureAwait(false);

        // #3637 — an attempt already opened under this reference is not a dead end, it is the checkout the
        // payer walked away from. Hand THAT one back: the provider-facing reference is unique per tenant, so
        // a second one cannot be created for this booking anyway, and re-deriving the same payload keeps this
        // the same charge rather than a second aimed at the same debt.
        switch (await CheckoutResumption.TryResumeAsync(sp, tenantId, orderId, existing, callbackUrl, returnUrl, cancellationToken).ConfigureAwait(false))
        {
            case CheckoutResumption.Outcome.Resumed resumed:
                return resumed.Checkout;
            case CheckoutResumption.Outcome.StillLive:
                return null;
            case CheckoutResumption.Outcome.Proceed proceed:
                existing = proceed.Status;
                break;
        }

        if (!existing.CanOpenCheckout)
            return null;

        // #5880 — the charge is what the order owes. It used to be `detail.PriceKopecks`, the slot's list price,
        // so a discounted trial (order: 300) was charged 500 and settled 200 over. An order that does not exist
        // yet (the BookingConfirmed outbox event has not drained) leaves the list price as the only figure —
        // right for a full-price class, wrong for a discounted trial, whose order is exactly what carries the
        // discount: refusing (null, the same answer as "not payable yet") beats guessing the wrong amount.
        if (ChargeKopecks(existing, booking.IsDiscountedTrial, detail.PriceKopecks ?? 0) is not { } chargeKopecks)
            return null;

        var (payerClientId, clientDisplayName) = await payer().ConfigureAwait(false);
        var onSiteAlternative = await PayerMayPayOnSiteAsync(sp, detail, tenantId, cancellationToken).ConfigureAwait(false);

        // #5047 — against whichever online provider the class's owner actually has Connected, not
        // assumed to be LiqPay.
        return await sp.GetRequiredService<GenerateOnlineCheckoutHandler>().HandleAsync(
            new GenerateOnlineCheckoutCommand(
                // #4544 — the class's owner takes the money (DEC-094 rule 1), not the venue.
                tenantId, detail.Owner.ToPayee(), payerClientId, orderId,
                chargeKopecks, detail.Title, callbackUrl, monobankWebHookUrl, returnUrl,
                ClientDisplayName: clientDisplayName, Provider: provider, OnSiteAlternative: onSiteAlternative),
            cancellationToken).ConfigureAwait(false);
    }


    public async Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(
        Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var conflicts = await sp.GetRequiredService<FlowOS.Web.Practitioner.GetPractitionerCalendarConflictsHandler>()
            .HandleAsync(new FlowOS.Web.Practitioner.GetPractitionerCalendarConflictsQuery(instructorActorId, startUtc, endUtc), cancellationToken)
            .ConfigureAwait(false);
        return conflicts.FirstOrDefault(c => c.SessionId == slotId);
    }

    public async Task CancelClassAsync(TenantId? tenantId, PlatformActorId actorId, Guid slotId, string reasonCode, IReadOnlyDictionary<Guid, ClassCancelOutcome>? outcomes, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var requestingActor = tenantId is null ? actorId : (PlatformActorId?)null;
        if (outcomes is { Count: > 0 })
        {
            await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Scheduling.CancelClassWithOutcomesService>().CancelAsync(
                tenantId, new ScheduleSlotId(slotId), reasonCode, requestingActor,
                outcomes.ToDictionary(o => new BookingId(o.Key), o => o.Value), cancellationToken).ConfigureAwait(false);
            return;
        }

        var handler = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Application.Commands.CancelSlotHandler>();
        await handler.HandleAsync(
            new FlowOS.Modules.Scheduling.Application.Commands.CancelSlotCommand(tenantId, new ScheduleSlotId(slotId), reasonCode, RequestingActorId: requestingActor),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PaidBookingForCancel>> GetPaidBookingsForCancelAsync(TenantId? tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        if (tenantId is not { } tenant)
            return [];

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var bookings = await sp.GetRequiredService<IBookingRepository>()
            .GetBySlotIdsAsync([new SlotId(slotId)], cancellationToken).ConfigureAwait(false);
        var payments = sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>();
        var clients = sp.GetRequiredService<IClientRepository>();

        var rows = new List<PaidBookingForCancel>();
        foreach (var booking in bookings.Where(b => b.Status != BookingStatus.Cancelled && b.TenantIdOrNull == tenant))
        {
            var status = await payments.HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, BookingPaymentOrderId.For(booking.Id.Value)), cancellationToken).ConfigureAwait(false);
            if (status.Status is not (PaymentStatus.Completed or PaymentStatus.Accepted) || status.AmountKopecks <= 0)
                continue;

            var isClient = booking.SubjectKind == BookingSubjectKind.Client;
            var client = isClient
                ? await clients.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(booking.ClientId.Value), tenant, cancellationToken).ConfigureAwait(false)
                : null;
            rows.Add(new PaidBookingForCancel(booking.Id.Value, client is null ? string.Empty : $"{client.FirstName} {client.LastName}".Trim(), status.AmountKopecks, isClient));
        }

        return rows;
    }

    public async Task OpenClassAsync(TenantId? tenantId, PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Application.Commands.OpenSlotForBookingHandler>();
        await handler.HandleAsync(
            new FlowOS.Modules.Scheduling.Application.Commands.OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slotId), tenantId is null ? actorId : null),
            cancellationToken).ConfigureAwait(false);
    }

    private static IReadOnlyList<string>? ClassDisciplines(EventDetailDto detail)
    {
        string[] slugs = [.. new[] { detail.Discipline }.Concat(detail.PartDisciplines ?? []).OfType<string>().Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        return slugs.Length > 1 ? slugs : null;
    }
}
