// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

/// <summary>The classes nearby that an empty-ish calendar of a student offers (#13112, boards CalendarWeekMixed / CalendarWeekEmptyRequest): the nearest class of each teacher of the
/// person's own city, one event per teacher. Those the person already has or follows are dropped by the calendar, which knows them.</summary>
public interface ICalendarNearbyClient
{
    Task<IReadOnlyList<IEventFeedItem>> GetAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
