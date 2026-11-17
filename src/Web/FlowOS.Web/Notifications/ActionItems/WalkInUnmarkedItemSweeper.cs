// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Entities;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Notifications.ActionItems;

// «Walk-in без відмітки» (DEC-362, #7921; owner 2026-10-17, #7328): admitting a walk-in is a booking and then a presence mark, in two modules with no common transaction
// (WalkInAdmissionClient). When the process dies between them the booking stands with nobody marked, and there is NO automatic rollback — money may already be involved. The clock
// finds such a booking ten minutes after it was made and asks the host: «Відмітити» or «Скасувати». One item per booking (the item's key), addressed to the space.
//
// Opened by the clock and closed by it: nothing announces «the mark happened for THIS booking» (a part does not know its booking), so each sweep also looks at the items still open
// and closes those whose booking was marked or cancelled in the meantime. An item that lapses unanswered is closed at the end of the class (its deadline).
// Composed in Web because it spans Booking, Scheduling, Attendance, CRM and Notifications. Dark behind Release.Attendance.WalkInUnmarkedItem until the row and the sheet exist.
public sealed class WalkInUnmarkedItemSweeper
{
    // How long a walk-in booking may stand unmarked before it is asked about: the admission is two quick writes, ten minutes is a process that is gone.
    internal static readonly TimeSpan Grace = TimeSpan.FromMinutes(10);

    // A sweeper that was late, or a host restarted, still finds a booking made this long ago; past it the class is over and the item would lapse at once.
    internal static readonly TimeSpan Lookback = TimeSpan.FromHours(12);

    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly FindOccurrenceBySlotQueryHandler _findOccurrence;
    private readonly GetActOccurrenceQueryHandler _getOccurrence;
    private readonly IClientRepository _clients;
    private readonly CreateActionItemHandler _create;
    private readonly ResolveActionItemsHandler _resolve;
    private readonly IActionItemRepository _items;
    private readonly IReleaseFlagGate _flags;
    private readonly ILogger<WalkInUnmarkedItemSweeper> _logger;

    public WalkInUnmarkedItemSweeper(
        IBookingRepository bookings, IScheduleSlotRepository slots, FindOccurrenceBySlotQueryHandler findOccurrence, GetActOccurrenceQueryHandler getOccurrence,
        IClientRepository clients, CreateActionItemHandler create, ResolveActionItemsHandler resolve, IActionItemRepository items, IReleaseFlagGate flags,
        ILogger<WalkInUnmarkedItemSweeper> logger)
    {
        _bookings = bookings;
        _slots = slots;
        _findOccurrence = findOccurrence;
        _getOccurrence = getOccurrence;
        _clients = clients;
        _create = create;
        _resolve = resolve;
        _items = items;
        _flags = flags;
        _logger = logger;
    }

    // Returns how many items were opened this sweep. `now` is passed in so the window is testable.
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.AttendanceWalkInUnmarkedItem))
            return 0;

        var opened = await OpenAsync(now, cancellationToken).ConfigureAwait(false);
        await CloseAnsweredAsync(now, cancellationToken).ConfigureAwait(false);
        return opened;
    }

    private async Task<int> OpenAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = await _bookings
            .GetConfirmedWalkInsConfirmedBetweenAsync(now - Lookback, now - Grace, cancellationToken).ConfigureAwait(false);

        var opened = 0;
        foreach (var booking in candidates)
        {
            // One booking's failure must not starve the ones behind it: it stays a candidate every sweep.
            try
            {
                if (await FactsAsync(booking, cancellationToken).ConfigureAwait(false) is not { } facts || facts.Marked || facts.EndUtc <= now)
                    continue;

                if (await _create.HandleAsync(
                        new CreateActionItemCommand(
                            booking.TenantId,
                            ActionItemRecipient.ForSpace(booking.TenantId),
                            ActionItemType.WalkInUnmarked,
                            ActionItemSubjectKind.Booking,
                            booking.Id.Value,
                            VisibleFromUtc: now,
                            DeadlineUtc: facts.EndUtc,
                            ClassStartsAtUtc: facts.StartUtc,
                            Now: now),
                        cancellationToken).ConfigureAwait(false))
                    opened++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "WalkInUnmarkedItem: booking {BookingId} skipped this sweep.", booking.Id.Value);
            }
        }

        return opened;
    }

    private async Task CloseAnsweredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var openIds = await _items
            .GetOpenSubjectIdsAsync(ActionItemType.WalkInUnmarked, ActionItemSubjectKind.Booking, cancellationToken).ConfigureAwait(false);
        if (openIds.Count == 0)
            return;

        var bookings = await _bookings.GetByIdsAsync([.. openIds.Select(id => new BookingId(id))], cancellationToken).ConfigureAwait(false);
        foreach (var booking in bookings)
        {
            try
            {
                var answered = booking.Status != BookingStatus.Confirmed
                    || (await FactsAsync(booking, cancellationToken).ConfigureAwait(false))?.Marked == true;
                if (answered)
                    await _resolve.HandleAsync(
                        new ResolveActionItemsCommand(ActionItemType.WalkInUnmarked, ActionItemSubjectKind.Booking, booking.Id.Value, now),
                        cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "WalkInUnmarkedItem: open item of booking {BookingId} not closed this sweep.", booking.Id.Value);
            }
        }
    }

    private readonly record struct Facts(bool Marked, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

    // Null when the class or its occurrence is gone or already sealed: there is nothing left to mark, and a sealed record is corrected on its own screen (DEC-390).
    private async Task<Facts?> FactsAsync(BookingAggregate booking, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(new ScheduleSlotId(booking.SlotId.Value), cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return null;

        var occurrenceId = await _findOccurrence
            .HandleAsync(new FindOccurrenceBySlotQuery(booking.TenantId, new FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId(booking.SlotId.Value)), cancellationToken)
            .ConfigureAwait(false);
        if (occurrenceId is not { } id)
            return null;

        var occurrence = await _getOccurrence.HandleAsync(new GetActOccurrenceQuery(booking.TenantId, new ActOccurrenceId(id)), cancellationToken).ConfigureAwait(false);
        if (occurrence is null || occurrence.Status == OccurrenceStatus.Sealed)
            return null;

        // The part of a walk-in is keyed by the CRM client, or by the person's platform account when the client is linked to one (WalkInAdmissionClient).
        var people = new HashSet<Guid> { booking.Subject.Id };
        if (booking.Subject.Kind == BookingSubjectKind.Client
            && await _clients.FindAsync(new CrmClientId(booking.Subject.Id), booking.TenantId, cancellationToken).ConfigureAwait(false) is { LinkedActorId: { } actor })
            people.Add(actor.Value);

        var marked = occurrence.Parts.Any(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present && p.Subject is { } s && people.Contains(s));
        return new Facts(marked, slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc);
    }
}
