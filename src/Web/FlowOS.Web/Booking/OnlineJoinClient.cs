// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingStatus = FlowOS.Modules.Booking.Domain.Entities.BookingStatus;

namespace FlowOS.Web.Booking;

public sealed class OnlineJoinClient : IOnlineJoinClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public OnlineJoinClient(IServiceScopeFactory scopeFactory, TimeProvider? clock = null)
    {
        _scopeFactory = scopeFactory;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<OnlineJoinResult> GetAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);

        if (slot is null || slot.Format != ClassFormat.Online)
            return OnlineJoinResult.NotAvailable;

        var isHost = IsPractitionerOwner(slot, viewer)
            || await sp.GetRequiredService<IsActorSlotInstructorHandler>()
                .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, viewer), cancellationToken).ConfigureAwait(false);

        var isParticipant = !isHost
            && await IsConfirmedParticipantAsync(sp, slot, viewer, cancellationToken).ConfigureAwait(false);

        return OnlineJoinDecision.Decide(slot, isHost, isParticipant, _clock.GetUtcNow());
    }

    private static bool IsPractitionerOwner(ScheduleSlot slot, PlatformActorId viewer) =>
        slot.Owner.Kind == SlotOwnerKind.Practitioner && slot.Owner.Id == viewer.Value;

    // Also asked by the conversation class card (#7874), so internal. A booking is keyed either by a CRM client (a studio's class — the person's client rows are found through
    // Client.LinkedActorId, across tenants because one person is a client of several studios) or by the platform
    // actor itself (a venue-less class). Only a CONFIRMED booking counts: a requested one has not been granted a
    // seat, and a cancelled one has lost it — so cancelling revokes access on the very next read.
    internal static async Task<bool> IsConfirmedParticipantAsync(
        IServiceProvider sp, ScheduleSlot slot, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var slotGuid = slot.Id.Value;

        var own = await bookings.FindByActorSubjectAsync(viewer, cancellationToken).ConfigureAwait(false);
        if (own.Any(b => b.SlotId.Value == slotGuid && b.Status == BookingStatus.Confirmed))
            return true;

        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(viewer, cancellationToken).ConfigureAwait(false);

        foreach (var client in clients)
        {
            var theirs = await bookings
                .GetByClientAcrossTenantsAsync(new BookingClientId(client.Id.Value), cancellationToken)
                .ConfigureAwait(false);

            if (theirs.Any(b => b.SlotId.Value == slotGuid && b.Status == BookingStatus.Confirmed))
                return true;
        }

        return false;
    }
}
