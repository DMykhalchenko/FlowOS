// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Booking;

public sealed class BookingStudentNoteClient : IBookingStudentNoteClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingStudentNoteClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<bool> SetAsync(
        Guid tenantId, Guid bookingId, PlatformActorId student, string? note, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        // Read-only: a person with no client row in this studio has no booking here to write on.
        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenant, student, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return false;

        try
        {
            await sp.GetRequiredService<SetBookingStudentNoteHandler>()
                .HandleAsync(
                    new SetBookingStudentNoteCommand(tenant, new BookingClientId(client.Id.Value), new BookingId(bookingId), note),
                    cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Not found / not allowed / too long: the caller's answer is «not saved», never a dead circuit —
            // and the codes are told apart by the form (500 characters) before they get here.
            return false;
        }
    }

    public async Task<OwnStudentNote?> GetOwnAsync(Guid tenantId, Guid bookingId, PlatformActorId student, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenant, student, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return null;

        var booking = await sp.GetRequiredService<IBookingRepository>()
            .FindAsync(new BookingId(bookingId), tenant, cancellationToken).ConfigureAwait(false);

        // The same two facts the write checks: a booking of this studio whose subject is the caller's own client.
        return booking is null || booking.TenantIdOrNull != tenant || booking.Subject.Id != client.Id.Value
            ? null
            : new OwnStudentNote(booking.StudentNote ?? string.Empty);
    }

    public async Task<IReadOnlyList<StudentNoteView>> GetForLeaderAsync(
        Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return [];

        // The leader of a class: its owning practitioner, or the studio instructor linked to this person. The
        // studio's host is NOT the leader by being the host — DEC-355 item 11: «only the leader reads it».
        var isLeader = (slot.Owner.Kind == SlotOwnerKind.Practitioner && slot.Owner.Id == viewer.Value)
            || await sp.GetRequiredService<IsActorSlotInstructorHandler>()
                .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, viewer), cancellationToken).ConfigureAwait(false);
        if (!isLeader)
            return [];

        var notes = await sp.GetRequiredService<GetSlotStudentNotesHandler>()
            .HandleAsync(new GetSlotStudentNotesQuery(new TenantId(tenantId), new BookingSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);

        return notes.Select(n => new StudentNoteView(n.BookingId.Value, n.Subject.Id, n.Note)).ToList();
    }
}
