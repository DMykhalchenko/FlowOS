// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7317 E3 — which classes «this and the following» means. A series is not an aggregate: its classes are independent ScheduleSlots sharing a RecurrenceGroupId, so
// «the following» is a read, and the edit form (how many will change) and the edit command (which ones) must read it the same way.
internal static class SlotSeries
{
    // Far enough past a 52-class weekly series (CreateSlotSeriesHandler.MaxOccurrences) to hold the whole of it.
    private static readonly TimeSpan Horizon = TimeSpan.FromDays(7 * 60);

    // The classes of the anchor's series that start AFTER it, are not cancelled and have not begun — earliest first. A class that is cancelled or already past is
    // not «following» in any sense an edit could reach; it is left out, not reported as a conflict. Empty for a class that belongs to no series.
    internal static async Task<IReadOnlyList<ScheduleSlot>> FollowingAsync(
        IScheduleSlotRepository repository, ScheduleSlot anchor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (anchor.RecurrenceGroupId is not { } groupId || anchor.TimeRange is not { } anchorRange)
            return [];

        var from = anchorRange.StartUtc;
        var inWindow = anchor.TenantId is { } tenantId
            ? await repository.GetActiveByTenantAndDateRangeAsync(tenantId, from, from + Horizon, cancellationToken).ConfigureAwait(false)
            // A venue-less class has no tenant: its series is read by its owner, who is the only one who may edit it (the single edit re-asserts that per class).
            : anchor.Owner.Kind == SlotOwnerKind.Practitioner
                ? await repository.GetOwnedOrLedInWindowAsync(new PlatformActorId(anchor.Owner.Id), [], from, from + Horizon, cancellationToken).ConfigureAwait(false)
                : [];

        return [.. inWindow
            .Where(s => s.Id != anchor.Id
                        && s.RecurrenceGroupId == groupId
                        && s.Status != ScheduleSlotStatus.Cancelled
                        && s.TimeRange is { } range && range.StartUtc > from && range.StartUtc > now)
            .OrderBy(s => s.TimeRange!.Value.StartUtc)];
    }

    // The studio's wall clock at an instant, with no zone attached: the unit a «same hour, next week» step is measured in.
    internal static DateTime LocalDateTime(DateTimeOffset instant, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(instant, zone).DateTime;

    // A wall-clock time back to an instant. An hour that does not exist (the spring-forward gap) is read by the platform with the standard offset, which is the same
    // instant as the first hour that does exist — 03:30 in the gap is 04:30 after it. An hour that happens twice (the autumn fall-back) takes its first occurrence — the
    // class starts at the earlier of the two, as a person reading the clock would expect.
    internal static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        var offset = zone.IsAmbiguousTime(unspecified) ? zone.GetAmbiguousTimeOffsets(unspecified).Max() : zone.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset).ToUniversalTime();
    }
}
