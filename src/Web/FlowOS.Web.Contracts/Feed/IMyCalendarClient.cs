// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Feed;

/// <summary>The calendar of one person for a reader that is not a page of the host (#13874): what the page «/calendar» gathers in its circuit.</summary>
public interface IMyCalendarClient
{
    /// <summary>The person's own classes of the window: those they booked or wait for, lead, or host.</summary>
    Task<MyCalendar> GetAsync(PlatformActorId actor, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>The public classes of the people and spaces the person follows.</summary>
    Task<IReadOnlyList<CalendarClass>> GetFollowedAsync(PlatformActorId actor, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
