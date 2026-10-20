// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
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
        var (result, _) = await GatherAsync(scope.ServiceProvider, slotId, viewer, cancellationToken).ConfigureAwait(false);
        return result;
    }

    // The one place the reveal is decided: load the slot, resolve host vs confirmed participant, and run the
    // guarded decision. GetAsync and JoinAsync BOTH go through here so the key's server step can never decide
    // reveal by a different rule than the read that drew the key — it returns the matched booking id too, which
    // only JoinAsync uses (to record the join). A null id means host-or-not-a-participant: nothing to record.
    private async Task<(OnlineJoinResult Result, BookingId? BookingId)> GatherAsync(
        IServiceProvider sp, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);

        if (slot is null || slot.Format != ClassFormat.Online)
            return (OnlineJoinResult.NotAvailable, null);

        var isHost = await IsHostOrInstructorAsync(sp, slot, viewer, cancellationToken).ConfigureAwait(false);

        var bookingId = isHost
            ? null
            : await FindConfirmedBookingIdAsync(sp, slot, viewer, cancellationToken).ConfigureAwait(false);

        var result = OnlineJoinDecision.Decide(slot, isHost, viewerIsConfirmedParticipant: bookingId is not null, _clock.GetUtcNow());
        return (result, bookingId);
    }

    // #7368 — the dock key's server step: the same guarded decision as GetAsync, and when the link is being
    // revealed to a CONFIRMED PARTICIPANT, record that they went in (publishing OnlineJoined) BEFORE the browser
    // opens the link. The host/instructor opening the room has no booking, so nothing is recorded for them; a
    // non-Revealed answer means the link is not opening, so nothing is recorded either. Idempotent downstream:
    // Booking.MarkOnlineJoined raises the event only on the first join, so a second tap is a no-op. Returns the
    // same OnlineJoinResult GetAsync would, so a failed/closed window still shows the one «не доступно» answer.
    public async Task<OnlineJoinResult> JoinAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var (result, bookingId) = await GatherAsync(sp, slotId, viewer, cancellationToken).ConfigureAwait(false);

        if (result.State == OnlineJoinState.Revealed && bookingId is { } id)
        {
            await sp.GetRequiredService<MarkBookingOnlineJoinedHandler>()
                .HandleAsync(new MarkBookingOnlineJoinedCommand(id, new BookingSlotId(slotId), _clock.GetUtcNow()), cancellationToken)
                .ConfigureAwait(false);
        }

        return result;
    }

    public async Task<OnlineRoomView?> GetRoomAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.Format != ClassFormat.Online)
            return null;

        var isHost = await IsHostOrInstructorAsync(sp, slot, viewer, cancellationToken).ConfigureAwait(false);
        if (!isHost)
            return null;

        // Across tenants on purpose: a class with no studio has bookings keyed by the person, and the slot id alone says whose they are.
        var confirmed = (await sp.GetRequiredService<IBookingRepository>()
                .GetBySlotIdsAsync([new BookingSlotId(slotId)], cancellationToken).ConfigureAwait(false))
            .Where(b => b.Status == BookingStatus.Confirmed)
            .ToList();

        return new OnlineRoomView(confirmed.Count(b => b.OnlineJoinedAtUtc is not null), confirmed.Count);
    }

    // The class's side of the door: its practitioner owner, its instructor, or — for a studio's class — one of the studio's Host accounts — never for a practitioner's class held in the studio's hall: TenantId there is the VENUE, not the owner,
    // and the owner's link is not the venue host's to read (DEC-094)
    // (D17-O2, #7376: «Відкрити» is the studio host's row too, and a row that opens a sheet without the room would be a dead end).
    private static async Task<bool> IsHostOrInstructorAsync(IServiceProvider sp, ScheduleSlot slot, PlatformActorId viewer, CancellationToken cancellationToken) =>
        IsPractitionerOwner(slot, viewer)
        || await sp.GetRequiredService<IsActorSlotInstructorHandler>()
            .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, viewer), cancellationToken).ConfigureAwait(false)
        || (slot is { Owner.Kind: SlotOwnerKind.Studio, TenantId: { } tenant }
            && await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, viewer, cancellationToken).ConfigureAwait(false));

    private static bool IsPractitionerOwner(ScheduleSlot slot, PlatformActorId viewer) =>
        slot.Owner.Kind == SlotOwnerKind.Practitioner && slot.Owner.Id == viewer.Value;

    // Also asked by the conversation class card (#7874), so internal. A booking is keyed either by a CRM client (a studio's class — the person's client rows are found through
    // Client.LinkedActorId, across tenants because one person is a client of several studios) or by the platform
    // actor itself (a venue-less class). Only a CONFIRMED booking counts: a requested one has not been granted a
    // seat, and a cancelled one has lost it — so cancelling revokes access on the very next read.
    internal static async Task<bool> IsConfirmedParticipantAsync(
        IServiceProvider sp, ScheduleSlot slot, PlatformActorId viewer, CancellationToken cancellationToken) =>
        await FindConfirmedBookingIdAsync(sp, slot, viewer, cancellationToken).ConfigureAwait(false) is not null;

    // #7368 — the same confirmed-participant lookup, but returning the matched booking's id so the join command
    // can record the join on it. IsConfirmedParticipantAsync is this reduced to a bool, so the two can never
    // disagree about who is a participant.
    internal static async Task<BookingId?> FindConfirmedBookingIdAsync(
        IServiceProvider sp, ScheduleSlot slot, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var slotGuid = slot.Id.Value;

        var own = await bookings.FindByActorSubjectAsync(viewer, cancellationToken).ConfigureAwait(false);
        var ownMatch = own.FirstOrDefault(b => b.SlotId.Value == slotGuid && b.Status == BookingStatus.Confirmed);
        if (ownMatch is not null)
            return ownMatch.Id;

        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(viewer, cancellationToken).ConfigureAwait(false);

        foreach (var client in clients)
        {
            var theirs = await bookings
                .GetByClientAcrossTenantsAsync(new BookingClientId(client.Id.Value), cancellationToken)
                .ConfigureAwait(false);

            var match = theirs.FirstOrDefault(b => b.SlotId.Value == slotGuid && b.Status == BookingStatus.Confirmed);
            if (match is not null)
                return match.Id;
        }

        return null;
    }
}
