// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7675 — a person's notes go with the person. Two subjects, because a booking has two: a studio client
// (CRM erased the client — ClientDataErased) and a platform actor (a venue-less booking; the account was
// deleted — PrivacyRequestCompleted/AccountDeletion). Internal: raised by the erasure signal, carries no actor.
public sealed record EraseClientStudentNotesCommand(TenantId TenantId, ClientId ClientId);

public sealed record EraseActorStudentNotesCommand(PlatformActorId ActorId);

public sealed class EraseStudentNotesHandler
{
    private readonly IBookingRepository _bookings;

    public EraseStudentNotesHandler(IBookingRepository bookings) => _bookings = bookings;

    // Idempotent by construction: a redelivery finds nothing still carrying a note. Returns how many it cleared.
    public async Task<int> HandleAsync(EraseClientStudentNotesCommand command, CancellationToken cancellationToken)
    {
        var rows = await _bookings
            .GetByClientAsync(command.TenantId, command.ClientId, 0, int.MaxValue, cancellationToken)
            .ConfigureAwait(false);

        return await ClearAsync(rows, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> HandleAsync(EraseActorStudentNotesCommand command, CancellationToken cancellationToken)
    {
        var rows = await _bookings.FindByActorSubjectAsync(command.ActorId, cancellationToken).ConfigureAwait(false);

        return await ClearAsync(rows, cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> ClearAsync(
        IReadOnlyList<FlowOS.Modules.Booking.Domain.Entities.Booking> rows, CancellationToken cancellationToken)
    {
        var withNote = rows.Where(r => r.StudentNote is not null).ToList();
        foreach (var row in withNote)
            row.ErasePersonalNote();

        if (withNote.Count > 0)
            await _bookings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return withNote.Count;
    }
}
