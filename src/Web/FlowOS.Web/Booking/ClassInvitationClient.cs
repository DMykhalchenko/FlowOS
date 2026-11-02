// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// DEC-394 (#9279; boards ActualStudentInvite, StudentInviteReceive) — what the STUDENT sees of a teacher's invitation, and their answer. The class's facts belong to Scheduling and the
// teacher's name to Practitioner, so they are composed here, as everywhere (no module references another). The invitation belongs to the person it names: for anyone else it reads as absent.
public sealed record ClassInvitationView(
    Guid BookingId, Guid SlotId, string ClassTitle, DateTimeOffset StartUtc, string? PlaceName, string TeacherName, int SeatsTaken, int Capacity, DateTimeOffset ExpiresAtUtc);

public interface IClassInvitationClient
{
    Task<ClassInvitationView?> GetAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken);

    Task AcceptAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken);
}

// ADR-0014: one child scope per operation — the sheet loads beside the feed on the one circuit.
public sealed class ClassInvitationClient : IClassInvitationClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;

    public ClassInvitationClient(IServiceScopeFactory scopeFactory, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _time = time;
    }

    public async Task<ClassInvitationView?> GetAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var bookings = sp.GetRequiredService<IBookingRepository>();

        var invitation = await bookings.FindInvitationAsync(new BookingId(bookingId), cancellationToken).ConfigureAwait(false);
        if (invitation is not { IsOpenInvitation: true } || invitation.Subject != BookingSubject.OfActor(student) || invitation.InviteExpiresAtUtc is not { } expires || expires <= _time.GetUtcNow())
            return null;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(invitation.SlotId.Value), cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return null;

        string? place = null;
        if (slot.HallId is { } hallId
            && (await sp.GetRequiredService<IHallNameLookup>().GetNamesAsync([hallId.Value], cancellationToken).ConfigureAwait(false)).TryGetValue(hallId.Value, out var hall))
            place = hall;

        var teacher = (await sp.GetRequiredService<IPractitionerClient>().GetOwnProfileAsync(new PlatformActorId(invitation.InvitedByActorId!.Value), cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
        var held = await bookings.CountConfirmedForSlotsAsync([invitation.SlotId], cancellationToken).ConfigureAwait(false);

        return new ClassInvitationView(
            invitation.Id.Value, slot.Id.Value, slot.Title, slot.ScheduledRange.StartUtc, place, teacher,
            held.TryGetValue(invitation.SlotId, out var taken) ? taken : 0, slot.Capacity ?? 0, expires);
    }

    public async Task AcceptAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var invitation = await sp.GetRequiredService<IBookingRepository>().FindInvitationAsync(new BookingId(bookingId), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.invitation_not_found");
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(invitation.SlotId.Value), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.invitation_not_found");

        await sp.GetRequiredService<AcceptBookingInvitationHandler>()
            .HandleAsync(new AcceptBookingInvitationCommand(student, new BookingId(bookingId), slot.Capacity ?? 0), cancellationToken).ConfigureAwait(false);
    }

    public async Task DeclineAsync(PlatformActorId student, Guid bookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DeclineBookingInvitationHandler>()
            .HandleAsync(new DeclineBookingInvitationCommand(student, new BookingId(bookingId)), cancellationToken).ConfigureAwait(false);
    }
}
