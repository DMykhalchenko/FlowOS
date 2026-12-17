// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Geo;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using NSubstitute;

namespace FlowOS.Tests.Component;

public sealed class CalendarNearbyClientTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static PractitionerSearchResultReadModel Teacher(Guid actor, string name) =>
        new(Guid.NewGuid(), name, name.ToLowerInvariant(), [new DisciplineSearchItemDto("Yoga", "wood")], actor, "Київ");

    private static CatalogClass Class(Guid slot, DateTimeOffset start) =>
        new(slot, "studio", "Studio", "Yoga", start, start.AddHours(1), null, 10, 5, null, false, false);

    private static CalendarNearbyClient Client(IReadOnlyList<PractitionerSearchResultReadModel> teachers, Dictionary<Guid, CatalogSubjectSchedule> byActor)
    {
        var discover = Substitute.For<IDiscoverClient>();
        discover.SearchPractitionersAsync(null, null, "Київ", null, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(teachers);
        var city = Substitute.For<IViewerProfileCityClient>();
        city.GetOwnCityAsync(Arg.Any<CancellationToken>()).Returns("Київ");
        var schedule = Substitute.For<IPublicScheduleClient>();
        schedule.GetCatalogScheduleAsync(Arg.Any<CatalogScheduleRequest>(), Arg.Any<CancellationToken>())
            .Returns(new CatalogSchedule(byActor, new Dictionary<Guid, CatalogSubjectSchedule>()));
        return new CalendarNearbyClient(discover, city, schedule, new FixedClock(Anchor));
    }

    [Fact]
    public async Task OneClassPerTeacher_TheNearestInTheWindow_StampedNearby_ByStart()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var inWindowLate = Class(Guid.NewGuid(), Anchor.AddDays(2));
        var inWindowEarly = Class(Guid.NewGuid(), Anchor.AddDays(1));
        var client = Client(
            [Teacher(a, "Anna"), Teacher(b, "Boris"), Teacher(c, "Clara")],
            new()
            {
                [a] = new([inWindowLate, Class(Guid.NewGuid(), Anchor.AddDays(3))], false, false, null),
                [b] = new([inWindowEarly], false, false, null),
                [c] = new([Class(Guid.NewGuid(), Anchor.AddDays(30))], false, false, null),
            });

        var items = await client.GetAsync(Anchor, Anchor.AddDays(7), CancellationToken.None);

        Assert.Equal([inWindowEarly.SlotId, inWindowLate.SlotId], items.Select(i => i.Id));
        Assert.All(items, i => Assert.Equal(CalendarEventSource.Nearby, i.CalendarSource));
    }

    [Fact]
    public async Task NoTeachersInTheCity_ReadsNoSchedule_AndReturnsNothing()
    {
        var client = Client([], []);

        Assert.Empty(await client.GetAsync(Anchor, Anchor.AddDays(7), CancellationToken.None));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
