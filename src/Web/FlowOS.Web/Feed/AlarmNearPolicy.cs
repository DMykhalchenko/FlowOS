// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

/// <summary>
/// The YELLOW quiet line (boards MainAlarmNear, ActualAlarmNear; owner 2026-11-14): «Тривога в частині Київської області · заняття за розкладом». It is shown on a page that lists a class of a
/// space that is RUNNING now or STARTS within <see cref="WindowMinutes"/>, while that space's oblast reads yellow or partial. The class is NOT in an alarm and the space's rule does not apply;
/// the line says only that something nearby is, and that the class runs as scheduled. A class that is in an alarm (the red card speaks for it), cancelled, a draft, moved or online is not
/// a class the line speaks about.
/// </summary>
public static class AlarmNearPolicy
{
    public const int WindowMinutes = 60;

    /// <summary>The spaces of the classes in the window — what the page asks the platform about.</summary>
    public static IReadOnlyList<Guid> SpacesInWindow(IEnumerable<IFeedItem> items, DateTimeOffset now) =>
        [.. InWindow(items, now).Select(c => c.Space).Distinct()];

    /// <summary>The region part of the line («Київської області») of the EARLIEST class in the window whose space has one, or null: no line.</summary>
    public static string? Region(IEnumerable<IFeedItem> items, DateTimeOffset now, IReadOnlyDictionary<Guid, string> regionBySpace) =>
        InWindow(items, now)
            .Where(c => regionBySpace.ContainsKey(c.Space))
            .OrderBy(c => c.Start)
            .Select(c => regionBySpace[c.Space])
            .FirstOrDefault();

    private static IEnumerable<(Guid Space, DateTimeOffset Start)> InWindow(IEnumerable<IFeedItem> items, DateTimeOffset now)
    {
        var until = now + TimeSpan.FromMinutes(WindowMinutes);

        foreach (var item in items)
        {
            switch (item)
            {
                case FeedEventItemDto row
                    when (row.SpaceId ?? row.StudioTenantId?.Value) is { } space && !row.Cancelled && !row.Draft && !row.InAlarm && !row.MovedPending
                         && row.Format != ClassFormat.Online && row.StartUtc < until && row.EndUtc > now:
                    yield return (space, row.StartUtc);
                    break;

                case SlotFeedItem { Slot: { TenantId: { } space } slot }
                    when slot.Status is nameof(ScheduleSlotStatus.BookingOpen) or nameof(ScheduleSlotStatus.Paused)
                         && slot.Format != nameof(ClassFormat.Online) && slot.StartUtc < until && slot.EndUtc > now:
                    yield return (space, slot.StartUtc);
                    break;
            }
        }
    }
}
