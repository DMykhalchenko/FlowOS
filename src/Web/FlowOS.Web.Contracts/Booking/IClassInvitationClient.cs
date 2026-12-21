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
