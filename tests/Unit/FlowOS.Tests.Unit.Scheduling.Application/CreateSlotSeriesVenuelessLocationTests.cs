// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7431 — a teacher's series with no studio (the event wizard's «особисто») is held at an address of her own, and every occurrence carries it, as a single venue-less class
// does. Before this the series command had no place to put it: the address a person typed would have been dropped.
public sealed class CreateSlotSeriesVenuelessLocationTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private static async Task<IReadOnlyList<FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot>> CreateAsync(string? location, GeoCoordinates? geo)
    {
        var start = DateTimeOffset.UtcNow.AddDays(5);
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var created = await handler.HandleAsync(
            new CreateSlotSeriesCommand(
                null, "Особисті заняття", start, start.AddHours(1), 8, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 3,
                CreatedByActorId: Teacher, Location: location, GeoLocation: geo),
            CancellationToken.None);

        var slots = new List<FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot>();
        foreach (var dto in created)
            slots.Add((await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None))!);
        return slots;
    }

    [Fact]
    public async Task EveryOccurrence_CarriesTheAddressAndThePoint_AndBelongsToTheTeacherAlone()
    {
        var point = GeoCoordinates.Create(50.45, 30.52);

        var slots = await CreateAsync("вул. Тестова, 1", point);

        Assert.Equal(3, slots.Count);
        Assert.All(slots, s =>
        {
            Assert.Equal("вул. Тестова, 1", s.Location);
            Assert.Equal(point, s.GeoLocation);
            Assert.Null(s.TenantId);
            Assert.Equal(SlotOwner.Practitioner(Teacher), s.Owner);
            Assert.Equal(SlotOrganizer.Self(Teacher), s.Organizer);
        });
    }

    // INV-SCH-020 (#8950) — an in-person series with no studio names its place, like a single class.
    [Fact]
    public async Task WithNoAddress_AndNoPoint_TheSeriesIsRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(null, null));

        Assert.Equal("schedule.place_required", ex.Message);
    }
}
