// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-255 D21-S2/S6/K9 — the one place a leader is replaced on «this class» or «this and every following class of the series», shared by the host's direct
// assignment of an instructor and the acceptance of a teacher. A series is not an aggregate: its classes are independent ScheduleSlots sharing a RecurrenceGroupId,
// so it is the same ScheduleSlot.ReplaceLeader called once per class, each keeping its OWN original leader.
internal static class LeaderReplacement
{
    // The classes a scope reaches, earliest first: the anchor itself, plus — for a series — every later class that is not cancelled and has not begun.
    internal static async Task<IReadOnlyList<ScheduleSlot>> ScopeAsync(
        IScheduleSlotRepository slots, ScheduleSlot anchor, SubstitutionScope scope, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (scope == SubstitutionScope.ThisClass)
            return [anchor];

        if (anchor.RecurrenceGroupId is null)
            throw new InvalidOperationException("substitution.series_requires_group");

        var following = await SlotSeries.FollowingAsync(slots, anchor, now, cancellationToken).ConfigureAwait(false);
        return [anchor, .. following];
    }

    // Refuses BEFORE anything changes if the new leader is busy at one of the affected classes — a replacement is all or nothing, never half a series.
    internal static async Task EnsureAvailableAsync(
        IScheduleSlotRepository slots,
        IPractitionerAvailabilityRepository availability,
        StudioInstructor newLeader,
        IReadOnlyList<ScheduleSlot> affected,
        CancellationToken cancellationToken)
    {
        foreach (var slot in affected)
        {
            if (slot.TimeRange is not { } range || slot.TenantId is not { } tenant)
                continue;

            await SlotAvailabilityGuard.EnsureAvailableAsync(slots, tenant, range.StartUtc, range.EndUtc, slot.HallId, newLeader.Id, slot.Id, cancellationToken)
                .ConfigureAwait(false);
            await PractitionerAvailabilityGuard.EnsureAvailableAsync(availability, newLeader.LinkedActorId, range, cancellationToken).ConfigureAwait(false);
        }
    }

    // The anchor must be replaceable (its refusal is the caller's answer); a LATER class of a series that cannot be — already led by the new person, without a
    // leader, or in a state no leader can be replaced in — is left as it is, not turned into a failure of the whole series. Returns the classes that changed.
    internal static IReadOnlyList<ScheduleSlot> Apply(
        IReadOnlyList<ScheduleSlot> affected, StudioInstructorId newLeader, DateTimeOffset now, bool anchorFirst = true)
    {
        var changed = new List<ScheduleSlot>();
        for (var i = 0; i < affected.Count; i++)
        {
            var slot = affected[i];
            if ((i > 0 || !anchorFirst) && !IsReplaceable(slot, newLeader, now))
                continue;

            slot.ReplaceLeader(newLeader, now);
            changed.Add(slot);
        }

        return changed;
    }

    private static bool IsReplaceable(ScheduleSlot slot, StudioInstructorId newLeader, DateTimeOffset now)
        => slot.InstructorId is { } current
            && current != newLeader
            && slot.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm
            && slot.TimeRange is { } range && range.StartUtc > now;
}
