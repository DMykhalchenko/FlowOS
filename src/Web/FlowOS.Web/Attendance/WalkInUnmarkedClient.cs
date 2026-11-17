// SPDX-License-Identifier: Apache-2.0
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
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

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

public sealed class WalkInUnmarkedClient : IWalkInUnmarkedClient
{
    public const string NotAllowed = "walk_in.not_allowed";
    public const string NotOpen = "act.occurrence_not_open";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAttendanceAdminClient _attendance;

    public WalkInUnmarkedClient(IServiceScopeFactory scopeFactory, IAttendanceAdminClient attendance)
    {
        _scopeFactory = scopeFactory;
        _attendance = attendance;
    }

    public async Task<WalkInUnmarkedResult> MarkAsync(Guid tenantId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        if (await StandingWalkInAsync(sp, tenant, bookingId, actor, cancellationToken).ConfigureAwait(false) is not { } booking)
            return WalkInUnmarkedResult.Failed(NotAllowed);

        // The conductor of the class answers for the mark, as at the admission: the same gate, so a host who is not the one conducting cannot write down a presence.
        if (!await _attendance.MayConductAsync(tenantId, booking.SlotId.Value, actor.Value, cancellationToken).ConfigureAwait(false))
            return WalkInUnmarkedResult.Failed("act.not_conductor");

        var occurrenceId = await sp.GetRequiredService<FindOccurrenceBySlotQueryHandler>()
            .HandleAsync(new FindOccurrenceBySlotQuery(tenant, new FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId(booking.SlotId.Value)), cancellationToken).ConfigureAwait(false);
        if (occurrenceId is not { } occurrence)
            return WalkInUnmarkedResult.Failed(NotOpen);

        // A client linked to a platform account is marked as that account, the way the admission marked them.
        var clientId = booking.Subject.Id;
        var linked = (await sp.GetRequiredService<IClientRepository>().FindAsync(new CrmClientId(clientId), tenant, cancellationToken).ConfigureAwait(false))?.LinkedActorId;
        var subject = linked is { } account
            ? TrustSubjectRef.From(account)
            : TrustSubjectRef.From(tenant, new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(clientId));

        try
        {
            await sp.GetRequiredService<RecordStudentPresentHandler>().HandleAsync(
                new RecordStudentPresentCommand(tenant, new ActOccurrenceId(occurrence), subject, TrustSubjectRef.From(actor), CommitKind.WalkIn),
                cancellationToken).ConfigureAwait(false);
            return WalkInUnmarkedResult.Done;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return WalkInUnmarkedResult.Failed(ex.Message);
        }
    }

    public async Task<WalkInUnmarkedResult> CancelAsync(Guid tenantId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        if (await StandingWalkInAsync(sp, tenant, bookingId, actor, cancellationToken).ConfigureAwait(false) is null)
            return WalkInUnmarkedResult.Failed(NotAllowed);

        try
        {
            await sp.GetRequiredService<CancelWalkInBookingHandler>()
                .HandleAsync(new CancelWalkInBookingCommand(tenant, new BookingId(bookingId), LeftUnmarked: true), cancellationToken).ConfigureAwait(false);
            return WalkInUnmarkedResult.Done;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return WalkInUnmarkedResult.Failed(ex.Message);
        }
    }

    // The caller administers the space AND an open «Walk-in без відмітки» item names this booking in it AND the booking is a walk-in that still stands. The sheet's ids come from the
    // client, so none of them is trusted on its own: the item is what the server has said is asked.
    private static async Task<BookingAggregate?> StandingWalkInAsync(
        IServiceProvider sp, TenantId tenant, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (!await sp.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(actor, tenant, cancellationToken).ConfigureAwait(false))
            return null;

        var open = await sp.GetRequiredService<IActionItemRepository>()
            .GetOpenBySubjectAsync(ActionItemType.WalkInUnmarked, ActionItemSubjectKind.Booking, bookingId, recipientRef: null, cancellationToken).ConfigureAwait(false);
        if (!open.Any(i => i.TenantId == tenant))
            return null;

        var booking = await sp.GetRequiredService<IBookingRepository>().FindAsync(new BookingId(bookingId), tenant, cancellationToken).ConfigureAwait(false);
        return booking is { Source: BookingSource.WalkIn, Status: BookingStatus.Confirmed } ? booking : null;
    }
}
