// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Memberships;

namespace FlowOS.Web.Booking;

// #7480 / DEC-276 — the one place that books a slot whose route is the ACTOR route: a practitioner's venue-less class (no tenant) or, with
// Release.Booking.RouteByOwner on, a practitioner's class in a studio's hall (the hall's tenant, still no studio Client). The two
// endpoints that used to ask «does the slot have a tenant» ask this instead, so the condition lives once.
public sealed class ActorSlotBooker
{
    private readonly CreateVenuelessBookingHandler _venueless;
    private readonly CreateBookingForActorOnTenantSlotHandler _onTenantSlot;
    private readonly IReleaseFlagGate _flags;
    private readonly TeacherAbonementForBooking? _teacherAbonement;

    // #12666 — teacherAbonement is optional only so the route-only callers' tests (CanBook / IsActorRouteInHall) build the booker without it; the host
    // registers it, so every real booking reads the student's abonement of the class's teacher.
    public ActorSlotBooker(
        CreateVenuelessBookingHandler venueless, CreateBookingForActorOnTenantSlotHandler onTenantSlot, IReleaseFlagGate flags,
        TeacherAbonementForBooking? teacherAbonement = null)
    {
        _venueless = venueless;
        _onTenantSlot = onTenantSlot;
        _flags = flags;
        _teacherAbonement = teacherAbonement;
    }

    // False for a slot this door must not book: a studio's own class (the Client route), or — flag off — a practitioner's class in a
    // hall, which is booked as before.
    // #7673 (R1): a confidential class is booked by the actor route whatever Release.Booking.RouteByOwner says — the flag decides when a hall class stops minting
    // the studio a client, and a confidential class must never mint one, so it cannot wait for the flag.
    public bool CanBook(ScheduleSlot slot) => BookingRouteSelector.For(slot) switch
    {
        { Kind: BookingRouteKind.Actor } when slot.IsConfidential => true,
        { Kind: BookingRouteKind.Actor, TenantOfPlace: null } => true,
        { Kind: BookingRouteKind.Actor } => _flags.IsEnabled(ReleaseFlags.BookingRouteByOwner),
        _ => false,
    };

    // The same answer for a caller that holds a slot's read model, not the aggregate: a practitioner-owned class in a hall is on the actor
    // route only while the flag is on. A venue-less one is excluded — those callers refuse it on the missing tenant already.
    // #7673 (R1): `confidential` is the slot's own switch (ScheduleSlotDto.Confidential); a confidential practitioner class in a hall is on the actor route with the flag off too.
    public bool IsActorRouteInHall(SlotOwner owner, Guid? tenantOfPlace, bool confidential = false) =>
        tenantOfPlace is not null && IsActorRouteOfHallClass(owner.Kind == SlotOwnerKind.Practitioner, confidential, _flags);

    // #11776 — the same rule for a caller that already knows the class is held in a hall and holds these two facts of it.
    public static bool IsActorRouteOfHallClass(bool ownedByPractitioner, bool confidential, IReleaseFlagGate flags) =>
        ownedByPractitioner && (confidential || flags.IsEnabled(ReleaseFlags.BookingRouteByOwner));

    // A door with no choice books a hybrid class in the hall (AttendanceModeDefaults).
    public Task<VenuelessBookingDto> BookAsync(
        ScheduleSlot slot, PlatformActorId actorId, BookingAuthor author, bool bookerIsSlotInstructor, CancellationToken cancellationToken)
        => BookAsync(slot, actorId, author, bookerIsSlotInstructor, AttendanceModeDefaults.For(slot.Format), cancellationToken);

    // #7558 — a guest door that shows the consent line: the booking records the editions in force (DEC-281). #14115 — and the touches it read: both are asked for, not
    // defaulted, because a door that left them out lost where the guest came from and nothing said so.
    public Task<VenuelessBookingDto> BookWithConsentAsync(
        ScheduleSlot slot, PlatformActorId actorId, BookingAuthor author, bool bookerIsSlotInstructor, ConsentRecord? consent,
        AttributionInfo? attribution, AttributionInfo? lastTouch, CancellationToken cancellationToken, string? studentNote = null)
        => BookAsync(slot, actorId, author, bookerIsSlotInstructor, AttendanceModeDefaults.For(slot.Format), attribution, cancellationToken, consent, lastTouch, studentNote);

    // #7377 — the student's own choice, from the booking sheet of a hybrid class.
    public Task<VenuelessBookingDto> BookAsync(
        ScheduleSlot slot, PlatformActorId actorId, BookingAuthor author, bool bookerIsSlotInstructor, AttendanceMode? attendanceMode, CancellationToken cancellationToken)
        => BookAsync(slot, actorId, author, bookerIsSlotInstructor, attendanceMode, attribution: null, cancellationToken);

    // #11751 — a door that read the visitor's first touch keeps it on the booking, as the studio route does.
    public async Task<VenuelessBookingDto> BookAsync(
        ScheduleSlot slot, PlatformActorId actorId, BookingAuthor author, bool bookerIsSlotInstructor, AttendanceMode? attendanceMode, AttributionInfo? attribution,
        CancellationToken cancellationToken, ConsentRecord? consent = null, AttributionInfo? lastTouch = null, string? studentNote = null)
    {
        var slotId = new SlotId(slot.Id.Value);
        var capacity = slot.Capacity ?? 0;
        var isOpen = slot.Status == ScheduleSlotStatus.BookingOpen;
        var teacherMembershipId = _teacherAbonement is null || bookerIsSlotInstructor
            ? null
            : await _teacherAbonement.FindAsync(slot, actorId, cancellationToken).ConfigureAwait(false);

        if (BookingRouteSelector.For(slot).TenantOfPlace is { } hall)
            return await _onTenantSlot.HandleAsync(
                new CreateBookingForActorOnTenantSlotCommand(
                    actorId, hall, slotId, capacity, SlotOwnerIsPractitioner: true, bookerIsSlotInstructor,
                    slot.ScheduledRange.StartUtc, isOpen, attribution, SlotFormat: slot.Format, AttendanceMode: attendanceMode, Consent: consent,
                    TeacherMembershipId: teacherMembershipId, LastTouch: lastTouch, StudentNote: studentNote)
                { Author = author },
                cancellationToken).ConfigureAwait(false);

        return await _venueless.HandleAsync(
            new CreateVenuelessBookingCommand(actorId, slotId, capacity, bookerIsSlotInstructor, slot.ScheduledRange.StartUtc, isOpen, attribution, SlotFormat: slot.Format, AttendanceMode: attendanceMode, Consent: consent, TeacherMembershipId: teacherMembershipId, LastTouch: lastTouch, StudentNote: studentNote) { Author = author },
            cancellationToken).ConfigureAwait(false);
    }
}
