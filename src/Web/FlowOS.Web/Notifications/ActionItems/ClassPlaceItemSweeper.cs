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

// «Додайте адресу заняття» (INV-SCH-020, #8950): an in-person class with no studio that was made before the rule has no place, and its owner is asked for one.
// Opened by the clock, not by an event: the class exists already, so no event announces it; and since the rule a new one cannot be made without a place, so what
// this finds is exactly the classes that predate it. Existing classes are not changed. Addressed to the practitioner who owns the class — it has no studio, so no space.
//
// Dark behind Release.Scheduling.ClassPlaceItem until the item's row exists (layer 4 of #8950, by the board): an item the feed cannot draw properly is not shown.
// Closed by ClassPlaceSet and by ClassCancelled (the two handlers beside this file); it lapses at the end of the class.
public sealed class ClassPlaceItemSweeper
{
    // A class further out than this gets its item when it comes closer; the sweep is every few minutes, so nothing is missed, only not asked yet.
    internal static readonly TimeSpan Horizon = TimeSpan.FromDays(90);

    private readonly IScheduleSlotRepository _slots;
    private readonly CreateActionItemHandler _create;
    private readonly IReleaseFlagGate _flags;
    private readonly ILogger<ClassPlaceItemSweeper> _logger;

    public ClassPlaceItemSweeper(IScheduleSlotRepository slots, CreateActionItemHandler create, IReleaseFlagGate flags, ILogger<ClassPlaceItemSweeper> logger)
    {
        _slots = slots;
        _create = create;
        _flags = flags;
        _logger = logger;
    }

    // Returns how many items were opened this sweep. `now` is passed in so the window is testable.
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.SchedulingClassPlaceItem))
            return 0;

        var candidates = await _slots.GetAllBookingOpenByDateRangeAsync(now, now + Horizon, cancellationToken).ConfigureAwait(false);

        var opened = 0;
        foreach (var slot in candidates)
        {
            if (!NeedsAPlace(slot) || slot.ScheduledRange.EndUtc <= now)
                continue;

            // One slot's failure must not starve the ones behind it in the batch: it stays a candidate every sweep.
            try
            {
                if (await _create.HandleAsync(
                        new CreateActionItemCommand(
                            TenantId: null,
                            ActionItemRecipient.From(RecipientRef.ForActor(slot.Owner.Id)),
                            ActionItemType.ClassPlace,
                            ActionItemSubjectKind.Slot,
                            slot.Id.Value,
                            VisibleFromUtc: now,
                            DeadlineUtc: slot.ScheduledRange.EndUtc,
                            ClassStartsAtUtc: slot.ScheduledRange.StartUtc,
                            Now: now),
                        cancellationToken).ConfigureAwait(false))
                    opened++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "ClassPlaceItem: slot {SlotId} skipped this sweep.", slot.Id.Value);
            }
        }

        return opened;
    }

    // The class is the practitioner's own, in person, in no studio's hall, and names no address and no point. A hosting-request draft is a request to a studio,
    // which gives it its hall; it is not open for booking, so it never reaches this far.
    private static bool NeedsAPlace(ScheduleSlot slot) =>
        slot.Format == ClassFormat.InPerson
        && !slot.TenantId.HasValue
        && slot.Owner.Kind == SlotOwnerKind.Practitioner
        && slot.GeoLocation is null
        && string.IsNullOrWhiteSpace(slot.Location);
}
