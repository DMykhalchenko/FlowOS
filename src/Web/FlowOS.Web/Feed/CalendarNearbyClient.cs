// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Geo;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

/// <summary>The classes nearby that an empty-ish calendar of a student offers (#13112, boards CalendarWeekMixed / CalendarWeekEmptyRequest): the nearest class of each teacher of the
/// person's own city, one event per teacher. Those the person already has or follows are dropped by the calendar, which knows them.</summary>
public interface ICalendarNearbyClient
{
    Task<IReadOnlyList<IEventFeedItem>> GetAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

public sealed class CalendarNearbyClient(
    IDiscoverClient discover, IViewerProfileCityClient city, IPublicScheduleClient schedule, TimeProvider clock) : ICalendarNearbyClient
{
    internal const int TeacherLimit = 60;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var locality = await city.GetOwnCityAsync(cancellationToken).ConfigureAwait(false);
        var teachers = await discover.SearchPractitionersAsync(null, null, string.IsNullOrWhiteSpace(locality) ? null : locality, null, TeacherLimit, cancellationToken).ConfigureAwait(false);
        if (teachers.Count == 0)
            return [];

        var catalog = await schedule.GetCatalogScheduleAsync(
            new CatalogScheduleRequest([.. teachers.Select(t => t.ActorId).Distinct()], [], clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);

        List<IEventFeedItem> items = [];
        foreach (var teacher in teachers)
        {
            if (!catalog.ByActor.TryGetValue(teacher.ActorId, out var subject))
                continue;

            var next = subject.Nearest.FirstOrDefault(c => c.StartUtc >= from && c.StartUtc < to);
            if (next is null)
                continue;

            items.Add(new DiscoverySlotFeedItemDto(
                next.SlotId, next.Title, next.StartUtc, next.EndUtc, next.StudioName ?? teacher.DisplayName, next.TenantSlug ?? string.Empty,
                next.InstructorName ?? teacher.DisplayName, next.Capacity, teacher.Disciplines.FirstOrDefault()?.Element, teacher.Disciplines.FirstOrDefault()?.Element, null,
                InstructorActorId: teacher.ActorId, CalendarSource: CalendarEventSource.Nearby));
        }

        return [.. items.DistinctBy(i => i.Id).OrderBy(i => i.StartUtc)];
    }
}
