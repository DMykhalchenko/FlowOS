// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Web.Booking;

// #6092, DEC-137 §4/§6 — the Booking module's own step of the orchestrated account merge (#5975),
// consuming PlatformAccountsMerged the same way every sibling module does (see
// FlowOS.Web.Telegram.PlatformAccountsMergedTelegramBindingHandler for the pattern this mirrors).
public sealed class PlatformAccountsMergedBookingSubjectHandler : IOutboxEventHandler
{
    private readonly MoveBookingSubjectsOnMergeHandler _handler;
    private readonly MoveWaitlistEntriesOnMergeHandler _waitlist;
    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotStartLookup _slotStarts;
    private readonly IServiceProvider _services;
    private readonly ILogger<PlatformAccountsMergedBookingSubjectHandler> _logger;

    public PlatformAccountsMergedBookingSubjectHandler(
        MoveBookingSubjectsOnMergeHandler handler,
        MoveWaitlistEntriesOnMergeHandler waitlist,
        IBookingRepository bookings,
        IScheduleSlotStartLookup slotStarts,
        IServiceProvider services,
        ILogger<PlatformAccountsMergedBookingSubjectHandler> logger)
    {
        _handler = handler;
        _waitlist = waitlist;
        _bookings = bookings;
        _slotStarts = slotStarts;
        _services = services;
        _logger = logger;
    }

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PlatformAccountsMergedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.platform_accounts_merged_unreadable");

        // #8674 — Booking cannot ask Scheduling when a class begins, and a duplicate seat is cancelled only while its class is still to come: the start of each class the retired person holds is brought here.
        var held = await _bookings.FindByActorSubjectAsync(PlatformActorId.From(payload.RetiredAccountId), cancellationToken).ConfigureAwait(false);
        var starts = held.Count == 0
            ? new Dictionary<ScheduleSlotId, DateTimeOffset>()
            : await _slotStarts.GetStartsAsync(held.Select(b => new ScheduleSlotId(b.SlotId.Value)).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var classStartBySlot = starts.ToDictionary(kv => new SlotId(kv.Key.Value), kv => kv.Value);

        await _handler.HandleAsync(
            new MoveBookingSubjectsOnMergeCommand(payload.SurvivorAccountId, payload.RetiredAccountId, classStartBySlot),
            cancellationToken).ConfigureAwait(false);

        // #12078 — the person's queue places in halls (actor entries) follow the bookings, so an offered seat reaches the survivor.
        var survivor = PlatformActorId.From(payload.SurvivorAccountId);
        var retired = PlatformActorId.From(payload.RetiredAccountId);
        var waitlist = await _waitlist.ForActorsAsync(survivor, retired, cancellationToken).ConfigureAwait(false);
        await WaitlistSeatOfferer.OfferMergeFreedAsync(
            _services, waitlist.Freed, BookingSubject.OfActor(retired), BookingSubject.OfActor(survivor), _logger, cancellationToken).ConfigureAwait(false);
    }

    // SurvivorAccountId/RetiredAccountId/MergeId are plain Guid on the event (not value objects), so they
    // serialize as bare JSON strings — unlike OperatorId (a PlatformActorId), which this consumer has no
    // use for and deliberately does not declare.
    private sealed record PlatformAccountsMergedPayload(
        Guid SurvivorAccountId, Guid RetiredAccountId, Guid MergeId, DateTimeOffset OccurredAtUtc);
}
