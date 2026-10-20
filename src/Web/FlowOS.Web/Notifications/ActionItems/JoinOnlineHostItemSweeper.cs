// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// «Відкрити» (D17-O2, DEC-232, #7376): the host and the instructor of an ONLINE class hold the same JoinOnline item as a participant, from
// 15 minutes before the start until the class ends. It is opened by the clock, not by an event: the class exists days before its window, and a
// reschedule or a change of instructor before the window must cost nothing — the recipient and the window are read at the moment they matter.
// Composed in Web because it spans Scheduling (the slot, the instructor's linked account) and Notifications (the item).
//
// Recipient, as the conductor of ActOccurrenceOpened is chosen: the instructor's linked platform account; else the space (the host conducts);
// a class with no studio belongs to its practitioner owner and is dark behind the same flag as its occurrence (DEC-364). Hybrid is not offered
// until the booking's AttendanceMode exists (DEC-233 item 5).
//
// Known gap, accepted: an item already open keeps the window it was created with if the class is rescheduled, or the person it was addressed
// to if the instructor changes, inside the 15 minutes — the participant's item has the same gap, and a closed item is never reopened.
public sealed class JoinOnlineHostItemSweeper
{
    // A sweeper that was late, or a host restarted mid-class, still finds a class that has started and not yet ended.
    internal static readonly TimeSpan Lookback = TimeSpan.FromHours(12);

    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly CreateActionItemHandler _create;
    private readonly IReleaseFlagGate _flags;
    private readonly ILogger<JoinOnlineHostItemSweeper> _logger;

    public JoinOnlineHostItemSweeper(
        IScheduleSlotRepository slots, IStudioInstructorRepository instructors, CreateActionItemHandler create, IReleaseFlagGate flags,
        ILogger<JoinOnlineHostItemSweeper> logger)
    {
        _logger = logger;
        _slots = slots;
        _instructors = instructors;
        _create = create;
        _flags = flags;
    }

    // Returns how many items were opened this sweep. `now` is passed in so the window is testable.
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = await _slots
            .GetAllBookingOpenByDateRangeAsync(now - Lookback, now + JoinOnlineOnBookingConfirmedActionItemHandler.VisibleLead, cancellationToken)
            .ConfigureAwait(false);

        var opened = 0;
        foreach (var slot in candidates)
        {
            if (slot.Format != ClassFormat.Online || slot.ScheduledRange.EndUtc <= now)
                continue;

            // One slot's failure (a data anomaly, a transient read) must not starve the tenants behind it in the batch: it stays a candidate
            // every minute, so without isolation it would hold every later slot back until it left the window.
            try
            {
                if (await RecipientForAsync(slot, cancellationToken).ConfigureAwait(false) is not { } recipient)
                    continue;

                if (await _create.HandleAsync(
                        new CreateActionItemCommand(
                            slot.TenantId,
                            recipient,
                            ActionItemType.JoinOnline,
                            ActionItemSubjectKind.Slot,
                            slot.Id.Value,
                            VisibleFromUtc: slot.ScheduledRange.StartUtc - JoinOnlineOnBookingConfirmedActionItemHandler.VisibleLead,
                            DeadlineUtc: slot.ScheduledRange.EndUtc,
                            ClassStartsAtUtc: slot.ScheduledRange.StartUtc,
                            Now: now),
                        cancellationToken).ConfigureAwait(false))
                    opened++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "JoinOnlineHostItem: slot {SlotId} skipped this sweep.", slot.Id.Value);
            }
        }

        return opened;
    }

    private async Task<ActionItemRecipient?> RecipientForAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        if (slot.InstructorId is { } instructorId)
        {
            var linked = (await _instructors.GetByIdsAsync([instructorId], cancellationToken).ConfigureAwait(false))
                .FirstOrDefault()?.LinkedActorId;
            if (linked is { } actor)
                return ActionItemRecipient.From(RecipientRef.ForActor(actor.Value));
        }

        // A practitioner's own class — in a hall of a studio or in none — is the practitioner's to open: TenantId on it is the VENUE, and the
        // venue's host does not read the owner's link (DEC-094). A class with no studio is dark behind the flag its occurrence is behind (DEC-364).
        if (slot.Owner.Kind == SlotOwnerKind.Practitioner)
            return slot.TenantId is not null || _flags.IsEnabled(ReleaseFlags.AttendanceStudioLessOccurrence)
                ? ActionItemRecipient.From(RecipientRef.ForActor(slot.Owner.Id))
                : null;

        return slot.TenantId is { } space ? ActionItemRecipient.ForSpace(space) : null;
    }
}
