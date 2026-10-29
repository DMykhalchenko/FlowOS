// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294 — slice 1b: the person · occurrence read model, Booking and CRM side. In Web because it takes events of two modules and
// hands Scheduling only ids and flags.
//
// Every handler re-reads the state the event speaks of (the booking, the queue entry) and writes THAT, not the event's own verb, so a
// retried or redelivered older event cannot put a flag back after a later one cleared it. Where the state cannot be re-read — a booking
// with no venue has no tenant to look it up by — the event's verb is the only evidence and is used.

// A booking's person: an account of their own, or a client of a studio who has signed in behind it. A client with no account has no
// Календар to show it in, so no row.
public sealed class OccurrenceRelationActorResolver
{
    private readonly IClientRepository _clients;

    public OccurrenceRelationActorResolver(IClientRepository clients) => _clients = clients;

    public async Task<PlatformActorId?> OfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken) =>
        (await _clients.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(clientId), tenantId, cancellationToken).ConfigureAwait(false))?.LinkedActorId;
}

public abstract class BookingOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;
    private readonly IBookingRepository _bookings;
    private readonly OccurrenceRelationActorResolver _actors;

    protected BookingOccurrenceRelationHandler(OccurrenceRelationHandler relations, IBookingRepository bookings, OccurrenceRelationActorResolver actors)
    {
        _relations = relations;
        _bookings = bookings;
        _actors = actors;
    }

    public abstract string EventType { get; }

    // What the event says when the booking cannot be re-read.
    protected abstract bool EventSaysConfirmed { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_event_unreadable");

        var tenant = payload.TenantId is { } t ? new TenantId(t.Value) : (TenantId?)null;

        // The first booking events (before July 2026) carry only the tenant and the booking id — no subject, no slot. The booking itself says both,
        // and a booking with a tenant can always be re-read, so the state is the evidence for those exactly as it is for the newer ones.
        var booking = tenant is { } scope
            ? await _bookings.FindAsync(new BookingId(payload.BookingId.Value), scope, cancellationToken).ConfigureAwait(false)
            : null;

        var subject = payload.Subject ?? (booking is null ? null : new SubjectPayload((int)booking.SubjectKind, booking.SubjectId));
        var slotId = payload.SlotId?.Value ?? booking?.SlotId.Value;
        if (subject is null || slotId is null)
            return;

        var actor = subject.Kind == (int)BookingSubjectKind.PlatformActor
            ? new PlatformActorId(subject.Id)
            : tenant is { } studio
                ? await _actors.OfClientAsync(studio, subject.Id, cancellationToken).ConfigureAwait(false)
                : null;
        if (actor is not { } person)
            return;

        var confirmed = tenant is not null
            ? booking?.Status == BookingStatus.Confirmed
            : EventSaysConfirmed;

        var slot = new ScheduleSlotId(slotId.Value);
        if (confirmed)
            await _relations.HandleAsync(new SetOccurrenceRelationCommand(person, slot, OccurrenceRelationFlags.Booked), cancellationToken).ConfigureAwait(false);
        else
            await _relations.HandleAsync(new ClearOccurrenceRelationCommand(person, slot, OccurrenceRelationFlags.Booked), cancellationToken).ConfigureAwait(false);
    }

    private sealed record BookingPayload(GuidValue? TenantId, GuidValue BookingId, SubjectPayload? Subject, GuidValue? SlotId);

    private sealed record SubjectPayload(int Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}

public sealed class BookingConfirmedOccurrenceRelationHandler : BookingOccurrenceRelationHandler
{
    public BookingConfirmedOccurrenceRelationHandler(OccurrenceRelationHandler relations, IBookingRepository bookings, OccurrenceRelationActorResolver actors)
        : base(relations, bookings, actors)
    {
    }

    public override string EventType => typeof(BookingConfirmed).FullName!;

    protected override bool EventSaysConfirmed => true;
}

public sealed class BookingCancelledOccurrenceRelationHandler : BookingOccurrenceRelationHandler
{
    public BookingCancelledOccurrenceRelationHandler(OccurrenceRelationHandler relations, IBookingRepository bookings, OccurrenceRelationActorResolver actors)
        : base(relations, bookings, actors)
    {
    }

    public override string EventType => typeof(BookingCancelled).FullName!;

    protected override bool EventSaysConfirmed => false;
}

// The queue: one flag, set while the entry is Queued and cleared in every other state. An offered seat (Promoted) is not "in the queue" any
// more — the person becomes Booked when the booking confirms — and an expired offer returns the person to the queue, which this reads as
// Queued again. So all six events of an entry mean the same thing: re-read it.
public abstract class WaitlistOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;
    private readonly IWaitlistRepository _waitlist;
    private readonly OccurrenceRelationActorResolver _actors;

    protected WaitlistOccurrenceRelationHandler(OccurrenceRelationHandler relations, IWaitlistRepository waitlist, OccurrenceRelationActorResolver actors)
    {
        _relations = relations;
        _waitlist = waitlist;
        _actors = actors;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<WaitlistPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.waitlist_event_unreadable");

        var tenant = new TenantId(payload.TenantId.Value);
        // DEC-282 (#8781) — an actor in a practitioner's queue IS the person; there is no CRM client to resolve them through.
        var resolved = payload.SubjectKind == FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor
            ? PlatformActorId.From(payload.ClientId.Value)
            : await _actors.OfClientAsync(tenant, payload.ClientId.Value, cancellationToken).ConfigureAwait(false);
        if (resolved is not { } person)
            return;

        var queued = (await _waitlist.FindAsync(new WaitlistEntryId(payload.EntryId.Value), tenant, cancellationToken).ConfigureAwait(false))?.Status == WaitlistStatus.Queued;

        var slot = new ScheduleSlotId(payload.SlotId.Value);
        if (queued)
            await _relations.HandleAsync(new SetOccurrenceRelationCommand(person, slot, OccurrenceRelationFlags.Waitlisted), cancellationToken).ConfigureAwait(false);
        else
            await _relations.HandleAsync(new ClearOccurrenceRelationCommand(person, slot, OccurrenceRelationFlags.Waitlisted), cancellationToken).ConfigureAwait(false);
    }

    private sealed record WaitlistPayload(
        GuidValue TenantId, GuidValue EntryId, GuidValue ClientId, GuidValue SlotId,
        FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind SubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client);

    private sealed record GuidValue(Guid Value);
}

public sealed class WaitlistEntryCreatedOccurrenceRelationHandler : WaitlistOccurrenceRelationHandler
{
    public WaitlistEntryCreatedOccurrenceRelationHandler(OccurrenceRelationHandler relations, IWaitlistRepository waitlist, OccurrenceRelationActorResolver actors)
        : base(relations, waitlist, actors)
    {
    }

    public override string EventType => typeof(WaitlistEntryCreated).FullName!;
}

public sealed class WaitlistEntryRemovedOccurrenceRelationHandler : WaitlistOccurrenceRelationHandler
{
    public WaitlistEntryRemovedOccurrenceRelationHandler(OccurrenceRelationHandler relations, IWaitlistRepository waitlist, OccurrenceRelationActorResolver actors)
        : base(relations, waitlist, actors)
    {
    }

    public override string EventType => typeof(WaitlistEntryRemoved).FullName!;
}

public sealed class WaitlistPromotedOccurrenceRelationHandler : WaitlistOccurrenceRelationHandler
{
    public WaitlistPromotedOccurrenceRelationHandler(OccurrenceRelationHandler relations, IWaitlistRepository waitlist, OccurrenceRelationActorResolver actors)
        : base(relations, waitlist, actors)
    {
    }

    public override string EventType => typeof(WaitlistPromoted).FullName!;
}

public sealed class WaitlistPromotionAcceptedOccurrenceRelationHandler : WaitlistOccurrenceRelationHandler
{
    public WaitlistPromotionAcceptedOccurrenceRelationHandler(OccurrenceRelationHandler relations, IWaitlistRepository waitlist, OccurrenceRelationActorResolver actors)
        : base(relations, waitlist, actors)
    {
    }

    public override string EventType => typeof(WaitlistPromotionAccepted).FullName!;
}

public sealed class WaitlistPromotionDeclinedOccurrenceRelationHandler : WaitlistOccurrenceRelationHandler
{
    public WaitlistPromotionDeclinedOccurrenceRelationHandler(OccurrenceRelationHandler relations, IWaitlistRepository waitlist, OccurrenceRelationActorResolver actors)
        : base(relations, waitlist, actors)
    {
    }

    public override string EventType => typeof(WaitlistPromotionDeclined).FullName!;
}

public sealed class WaitlistPromotionExpiredOccurrenceRelationHandler : WaitlistOccurrenceRelationHandler
{
    public WaitlistPromotionExpiredOccurrenceRelationHandler(OccurrenceRelationHandler relations, IWaitlistRepository waitlist, OccurrenceRelationActorResolver actors)
        : base(relations, waitlist, actors)
    {
    }

    public override string EventType => typeof(WaitlistPromotionExpired).FullName!;
}

// A client who signs in behind their studio client (an invitation accepted) now has an account to show things in: the bookings and the
// queue places the client already had get their rows, for the classes still to come. Later ones arrive through the events above.
public sealed class ClientInvitationAcceptedOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private const int PageSize = 500;

    private readonly OccurrenceRelationHandler _relations;
    private readonly IBookingRepository _bookings;
    private readonly IWaitlistRepository _waitlist;

    public ClientInvitationAcceptedOccurrenceRelationHandler(OccurrenceRelationHandler relations, IBookingRepository bookings, IWaitlistRepository waitlist)
    {
        _relations = relations;
        _bookings = bookings;
        _waitlist = waitlist;
    }

    public string EventType => typeof(ClientInvitationAccepted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClientInvitationAcceptedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.client_invitation_accepted_unreadable");

        var tenant = new TenantId(payload.TenantId.Value);
        var client = new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(payload.ClientId.Value);
        var person = new PlatformActorId(payload.AcceptedBy.Value);

        for (var skip = 0; ; skip += PageSize)
        {
            var page = await _bookings.GetByClientAsync(tenant, client, skip, PageSize, cancellationToken).ConfigureAwait(false);
            foreach (var booking in page.Where(b => b.Status == BookingStatus.Confirmed))
            {
                await _relations
                    .HandleAsync(new SetOccurrenceRelationCommand(person, new ScheduleSlotId(booking.SlotId.Value), OccurrenceRelationFlags.Booked, OnlyComing: true), cancellationToken)
                    .ConfigureAwait(false);
            }

            if (page.Count < PageSize)
                break;
        }

        foreach (var entry in (await _waitlist.GetQueuedByClientsAcrossTenantsAsync([client], cancellationToken).ConfigureAwait(false)).Where(e => e.TenantId == tenant))
        {
            await _relations
                .HandleAsync(new SetOccurrenceRelationCommand(person, new ScheduleSlotId(entry.SlotId.Value), OccurrenceRelationFlags.Waitlisted, OnlyComing: true), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private sealed record ClientInvitationAcceptedPayload(GuidValue TenantId, GuidValue ClientId, GuidValue AcceptedBy);

    private sealed record GuidValue(Guid Value);
}
