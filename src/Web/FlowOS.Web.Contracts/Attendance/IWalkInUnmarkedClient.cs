// SPDX-License-Identifier: Apache-2.0
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Attendance;

/// <summary>
/// #7921 / DEC-362 — the two answers of «Walk-in без відмітки»: the host marks the person present, or cancels the booking. Composed in Web because the booking is Booking's, the mark
/// is Attendance's, and the person's card is CRM's; each resolves its handlers from a fresh child scope (ADR-0014).
/// </summary>
public interface IWalkInUnmarkedClient
{
    Task<WalkInUnmarkedResult> MarkAsync(Guid tenantId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken);

    Task<WalkInUnmarkedResult> CancelAsync(Guid tenantId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken);
}

public sealed record WalkInUnmarkedResult(bool IsSuccess, string? ErrorCode = null)
{
    public static readonly WalkInUnmarkedResult Done = new(true);

    public static WalkInUnmarkedResult Failed(string code) => new(false, code);
}
