// SPDX-License-Identifier: Apache-2.0
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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
    IReadOnlyList<string>? Disciplines = null,
    // #13513 — «cancel if too few book»: how many are needed and the moment of the check; both null when the class has no rule.
    int? AutoCancelMin = null,
    DateTimeOffset? AutoCancelCheckUtc = null)
{
    public bool IsOnline => Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online);

    public bool IsHybrid => Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid);

    public int HallRemaining => Math.Max(0, Capacity - HallBooked);

    public bool IsIndividual => EventType == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleEventType.Individual);

    public int Remaining => Math.Max(0, Capacity - Booked);
    // DEC-233 — the online part of a hybrid class has no limit, so a full hall does not close the class. An individual class is one person, whichever way they come.
    public bool IsFull => Capacity > 0 && Booked >= Capacity && (!IsHybrid || IsIndividual);

    // No seat to sit in: the hall of a hybrid class, the class itself otherwise. The queue, an offered seat and a booking that takes a seat are for these.
    public bool IsHallFull => IsHybrid && !IsIndividual ? Capacity > 0 && HallRemaining == 0 : IsFull;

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

    // #13818 (DEC-455) — the viewer's own discount this class would take, read before they book. Null: none, or a class that takes none. Read-only.
    Task<FlowOS.Web.Booking.CouponOffer?> GetCouponOfferAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<FlowOS.Web.Booking.CouponOffer?>(null);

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
