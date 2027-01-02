// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// #6523 Part 3 — the Blazor-Server-side counterpart of VenuelessBookingEndpoints.cs's own minimal-API
// route. NOT a self-HTTP-call to that endpoint: every other I*Client in src/Web (EventDetailClient,
// ScheduleAdminClient, ...) resolves its handlers directly from a per-operation DI scope rather than
// re-entering the app over HTTP, and this client follows the same convention — it replicates the
// endpoint's own guard order and error keys exactly (see below) rather than sharing code with it,
// because the endpoint is the door for a caller with no Blazor circuit (a raw HTTP client, a future
// bot integration); this door is for one that already has a DI scope and an authenticated
// ClaimsPrincipal on it. Keeping both readable independently was judged better than factoring a
// third, shared internal method neither caller could see in full at its own call site.
public interface IVenuelessBookingClient
{
    // `attribution` is the visitor's first touch where the door could read it (#11751), otherwise null.
    // `consent` is what the person agreed to by this booking where the sheet asked (#7558), otherwise null.
    // `attendanceMode` is the person's choice for a hybrid class (#14075); null where the door asks none, and the hall is taken.
    Task<VenuelessBookingDto> BookAsync(Guid slotId, PlatformActorId actorId, BookingAuthor author, AttributionInfo? attribution, CancellationToken cancellationToken, ConsentRecord? consent = null, AttributionInfo? lastTouch = null, string? studentNote = null, AttendanceMode? attendanceMode = null);
}
