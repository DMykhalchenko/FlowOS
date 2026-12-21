// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

/// <summary>A class inside the rented window, as the cancel sheet names it (D18-T2).</summary>
public sealed record TeacherRentalClass(Guid SlotId, string Title, DateTimeOffset StartsUtc, int Booked);

/// <summary>
/// What a teacher sees before cancelling their own rental (D18-T1, T2). <paramref name="DueKopecks"/> is what stays owed if they cancel
/// now: zero while the window is free, and zero when the charge is already settled, waived or cancelled.
/// </summary>
public sealed record TeacherRentalCancellation(
    Guid RequestId,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    DateTimeOffset FreeUntilUtc,
    bool IsFree,
    long DueKopecks,
    IReadOnlyList<TeacherRentalClass> Classes,
    bool FitsOnlineQuota,
    string? DefaultMeetingLink);

/// <summary>
/// The requester's side of «Скасувати оренду» (#13161). The actor comes from the session; the landlord studio and the request are resolved
/// from the actor's own requests, so a lease or request id from the page cannot reach another person's rental.
/// </summary>
public interface ITeacherRentalCancelClient
{
    /// <summary>Null when the lease is not a rental of this actor that can still be cancelled.</summary>
    Task<TeacherRentalCancellation?> GetForLeaseAsync(PlatformActorId actor, Guid leaseId, CancellationToken cancellationToken);

    /// <summary>The same preview for the request just made; null unless it is this actor's confirmed rental that can still be cancelled.</summary>
    Task<TeacherRentalCancellation?> GetForRequestAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken);

    /// <summary>False when the request is not this actor's. Domain refusals (the window began, the quota is taken) are thrown.</summary>
    Task<bool> CancelAsync(
        PlatformActorId actor, Guid requestId, RentalCancellationClassChoice choice, string? meetingLink, CancellationToken cancellationToken);
}
