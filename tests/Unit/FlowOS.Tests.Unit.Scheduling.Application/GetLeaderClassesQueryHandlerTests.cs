// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7463 (DEC-269, D25-K2) — the classes of a leader across every organiser, cut to what the leader may read: their own classes, and from a foreign studio the date and the class only.
public sealed class GetLeaderClassesQueryHandlerTests
{
    private static readonly TenantId ForeignStudio = TenantId.New();
    private static readonly TenantId MySpace = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset From = Now.AddDays(-14);
    private static readonly DateTimeOffset To = Now.AddDays(7);
    private static readonly HallId Hall = HallId.New();

    // A class that took place is a BookingOpen one: no later status says it was held. The fixture itself is a draft.
    private static ScheduleSlot Opened(ScheduleSlot slot)
    {
        slot.OpenBooking(silent: true, nowUtc: slot.ScheduledRange.StartUtc.AddDays(-30));
        return slot;
    }

    private static TimeRange At(DateTimeOffset start) => new(start, start.AddHours(1));

    private static async Task<IReadOnlyList<LeaderClassDto>> Ask(
        PlatformActorId leader, IEnumerable<ScheduleSlot> slots, IEnumerable<StudioInstructor> roster, params TenantId[] ownSpaces)
    {
        var slotRepository = new FakeScheduleSlotRepository();
        foreach (var slot in slots)
            await slotRepository.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        foreach (var instructor in roster)
            await instructors.AddAsync(instructor, CancellationToken.None);

        return await new GetLeaderClassesQueryHandler(slotRepository, instructors)
            .HandleAsync(new GetLeaderClassesQuery(leader, [.. ownSpaces.Select(s => s.Value)], From, To), CancellationToken.None);
    }

    [Fact]
    public async Task EveryOrganiser_ContributesItsOwnClassesOfTheLeader_WithWhereTheyWereAndWhoIsPaid()
    {
        var leader = new PlatformActorId(Guid.NewGuid());
        var inStudio = StudioInstructor.Create(ForeignStudio, "Olena");
        inStudio.LinkActor(leader);
        var inMySpace = StudioInstructor.Create(MySpace, "Olena");
        inMySpace.LinkActor(leader);

        var personal = Opened(ScheduleSlot.CreateHistoricalFixture(null, "Park Yoga", At(Now.AddDays(-5)), 12, "Hatha", null, ownedBy: SlotOwner.Practitioner(leader)));
        var hired = Opened(ScheduleSlot.CreateHistoricalFixture(ForeignStudio, "Rented Hall", At(Now.AddDays(-4)), 8, "Hatha", Hall, ownedBy: SlotOwner.Practitioner(leader)));
        var led = Opened(ScheduleSlot.CreateHistoricalFixture(ForeignStudio, "Studio Class", At(Now.AddDays(-3)), 20, "Hatha", Hall, inStudio.Id));
        var inMine = Opened(ScheduleSlot.CreateHistoricalFixture(MySpace, "My Space Class", At(Now.AddDays(-2)), 15, "Hatha", Hall, inMySpace.Id));

        var result = await Ask(leader, [personal, hired, led, inMine], [inStudio, inMySpace], MySpace);

        Assert.Equal(["Park Yoga", "Rented Hall", "Studio Class", "My Space Class"], result.Select(c => c.Title));
        Assert.Equal((LeaderClassPlace.Personal, LeaderClassPaidTo.Leader, 12), Facts(result, "Park Yoga"));
        Assert.Equal((LeaderClassPlace.Studio, LeaderClassPaidTo.Leader, 8), Facts(result, "Rented Hall"));
        Assert.Equal((LeaderClassPlace.OwnSpace, LeaderClassPaidTo.OwnSpace, 15), Facts(result, "My Space Class"));
    }

    private static (LeaderClassPlace, LeaderClassPaidTo, int?) Facts(IReadOnlyList<LeaderClassDto> result, string title)
    {
        var c = result.Single(r => r.Title == title);
        return (c.Place, c.PaidTo, c.Capacity);
    }

    // D25-K2: a foreign studio gives the fact «я там вів» — the date and the class — and nothing else. Its places are its own data.
    [Fact]
    public async Task AClassLedInAForeignStudio_IsADateAndATitle_WithNoPlacesAndPaidToTheStudio()
    {
        var leader = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(ForeignStudio, "Olena");
        instructor.LinkActor(leader);
        var led = Opened(ScheduleSlot.CreateHistoricalFixture(ForeignStudio, "Studio Class", At(Now.AddDays(-3)), 20, "Hatha", Hall, instructor.Id, priceKopecks: 25_000, description: "secret"));

        var only = Assert.Single(await Ask(leader, [led], [instructor]));

        Assert.Equal(LeaderClassPlace.Studio, only.Place);
        Assert.Equal(LeaderClassPaidTo.Studio, only.PaidTo);
        Assert.Null(only.Capacity);
        Assert.Equal(ForeignStudio.Value, only.TenantId);
        Assert.Equal(led.ScheduledRange.StartUtc, only.StartUtc);
    }

    [Fact]
    public async Task OnlyTheLeadersOwnClasses_NeverTheStudiosWholeBook_NorAnotherLeadersClass()
    {
        var leader = new PlatformActorId(Guid.NewGuid());
        var other = new PlatformActorId(Guid.NewGuid());
        var mine = StudioInstructor.Create(ForeignStudio, "Olena");
        mine.LinkActor(leader);
        var colleague = StudioInstructor.Create(ForeignStudio, "Ihor");
        colleague.LinkActor(other);

        var ledByMe = Opened(ScheduleSlot.CreateHistoricalFixture(ForeignStudio, "Mine", At(Now.AddDays(-3)), 10, "Hatha", Hall, mine.Id));
        var ledByColleague = Opened(ScheduleSlot.CreateHistoricalFixture(ForeignStudio, "Colleague", At(Now.AddDays(-3)), 10, "Hatha", Hall, colleague.Id));
        var othersPersonal = Opened(ScheduleSlot.CreateHistoricalFixture(null, "Beach", At(Now.AddDays(-3)), 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(other)));

        var result = await Ask(leader, [ledByMe, ledByColleague, othersPersonal], [mine, colleague]);

        Assert.Equal("Mine", Assert.Single(result).Title);
    }

    // DEC-254: a leader without an account has no actor, so nothing is ever reached through them — and nobody else is handed their classes.
    [Fact]
    public async Task AnInstructorWithNoAccount_HasNoOverview_AndTheirClassesBelongToNoActor()
    {
        var anyone = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(ForeignStudio, "No account");
        var led = Opened(ScheduleSlot.CreateHistoricalFixture(ForeignStudio, "Led by instructor", At(Now.AddDays(-3)), 10, "Hatha", Hall, instructor.Id));

        Assert.Empty(await Ask(anyone, [led], [instructor]));
    }

    [Fact]
    public async Task ADraft_ACancelledClass_AndAClassOutsideTheWindow_AreNotClassesTheLeaderLed()
    {
        var leader = new PlatformActorId(Guid.NewGuid());
        var cancelled = Opened(ScheduleSlot.CreateHistoricalFixture(null, "Cancelled", At(Now.AddDays(-3)), 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(leader)));
        cancelled.Cancel("host.cancelled", Now.AddDays(-5));
        var outside = Opened(ScheduleSlot.CreateHistoricalFixture(null, "Outside", At(To.AddHours(1)), 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(leader)));
        var onTheEnd = Opened(ScheduleSlot.CreateHistoricalFixture(null, "On the end", At(To), 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(leader)));
        var draft = ScheduleSlot.CreateHistoricalFixture(null, "Draft", At(Now.AddDays(-2)), 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(leader));
        var kept = Opened(ScheduleSlot.CreateHistoricalFixture(null, "Kept", At(Now.AddDays(-1)), 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(leader)));

        var result = await Ask(leader, [cancelled, outside, onTheEnd, draft, kept], []);

        Assert.Equal("Kept", Assert.Single(result).Title);
    }

    [Fact]
    public async Task AClassTheLeaderBothOwnsAndLeads_IsOneClass()
    {
        var leader = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(ForeignStudio, "Olena");
        instructor.LinkActor(leader);
        var both = Opened(ScheduleSlot.CreateHistoricalFixture(ForeignStudio, "Both", At(Now.AddDays(-1)), 10, "Hatha", Hall, instructor.Id, ownedBy: SlotOwner.Practitioner(leader)));

        Assert.Single(await Ask(leader, [both], [instructor]));
    }
}
