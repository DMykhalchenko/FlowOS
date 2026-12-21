// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public enum InvitableClassState
{
    Free = 0,
    AlreadyBooked = 1,
    AlreadyInvited = 2,
    Full = 3,
}

// DEC-394 (#9279; boards StudentEnrolClass, MyStudentCardInvited) — what the TEACHER sees of inviting a student to a class of their own. A class the person already holds a seat in,
// is already invited to, or that has no seat left stays in the list with its reason (board: muted, never hidden).
public sealed record InvitableClass(Guid SlotId, string Title, DateTimeOffset StartUtc, int FreeSeats, int Capacity, InvitableClassState State, DateTimeOffset? InvitedUntilUtc);

public sealed record OpenInvitationView(Guid BookingId, string ClassTitle, DateTimeOffset StartUtc, DateTimeOffset ExpiresAtUtc);

public interface ITeacherInvitationClient
{
    Task<IReadOnlyList<InvitableClass>> GetClassChoicesAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);

    Task<IReadOnlyList<OpenInvitationView>> GetOpenInvitationsAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);

    Task InviteAsync(PlatformActorId teacher, PlatformActorId student, Guid slotId, CancellationToken cancellationToken);
}
