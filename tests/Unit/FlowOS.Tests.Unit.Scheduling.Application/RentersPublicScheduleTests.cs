// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7407 / DEC-238 items 8 and 11, DEC-236 item 4 — the public schedule of a space reads by the landlord's tenant, lists a renting teacher's class held in a hall of
// the space, and leaves out a class kept out of the public feed, a by-invitation one, and a renter's class that was moved online («не в залі»).
public sealed class RentersPublicScheduleTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly TenantId Landlord = TenantId.New();
    // Far ahead on purpose: ScheduleSlot.Create refuses a start in the real past, so a date near "today" goes red the day the calendar catches up with it.
    private static readonly DateTimeOffset Now = new(2099, 1, 5, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(2);

    private static ScheduleSlot Rented(TenantId tenant, string title, SlotOwner? owner = null, bool byInvitation = false)
    {
        var slot = ScheduleSlot.Create(
            tenant, title, new TimeRange(Start, Start.AddHours(1)), byInvitation ? 1 : 10, "yoga", HallId.New(),
            ownedBy: owner ?? SlotOwner.Practitioner(PlatformActorId.New()), eventType: byInvitation ? ScheduleEventType.Individual : ScheduleEventType.Class,
            byInvitation: byInvitation);
        slot.OpenBooking();
        return slot;
    }

    private static async Task<FakeScheduleSlotRepository> SeedAsync(params ScheduleSlot[] slots)
    {
        var repo = new FakeScheduleSlotRepository();
        foreach (var slot in slots)
            await repo.AddAsync(slot, CancellationToken.None);

        return repo;
    }

    private static async Task<IReadOnlyList<PublicClassSlot>> CalendarAsync(FakeScheduleSlotRepository repo, TenantId tenant)
        => await new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetPublicClassCalendarQuery(tenant, Now, Now.AddDays(7)), _ => Task.FromResult(0), CancellationToken.None);

    [Fact]
    public async Task ARentersClassInAHallOfTheSpace_IsOnThePublicCalendar()
    {
        var rented = Rented(Landlord, "Віньяса");

        var result = await CalendarAsync(await SeedAsync(rented), Landlord);

        Assert.Equal(rented.Id.Value, Assert.Single(result).Id);
    }

    [Fact]
    public async Task ARentersClassMovedOnline_IsOnNoPublicReader()
    {
        var shown = Rented(Landlord, "Віньяса");
        var moved = Rented(Landlord, "Хатха");
        moved.MoveOnline(Room, Now);
        var repo = await SeedAsync(shown, moved);

        var calendar = await CalendarAsync(repo, Landlord);
        var available = await new GetAvailableSlotsHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetAvailableSlotsQuery(Landlord, Now, Now.AddDays(7)), _ => Task.FromResult(0), CancellationToken.None);
        var open = await new GetPublicOpenSlotsHandler(repo, new FakeStudioInstructorRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetPublicOpenSlotsQuery(Now, Now.AddDays(7)), CancellationToken.None);

        Assert.Equal(shown.Id.Value, Assert.Single(calendar).Id);
        Assert.Equal(shown.Id.Value, Assert.Single(available).Id);
        Assert.Equal(shown.Id.Value, Assert.Single(open).SlotId);
    }

    [Fact]
    public async Task AnOnlineClassOfTheSpaceItself_IsNotMarkedNotInTheHall()
    {
        var own = ScheduleSlot.Create(Landlord, "Онлайн", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", null,
            format: ClassFormat.Online, meetingLink: Room);
        own.OpenBooking();

        Assert.False(own.IsNotInHall);
        Assert.Single(await CalendarAsync(await SeedAsync(own), Landlord));
    }

    [Fact]
    public async Task AClassKeptOutOfThePublicFeed_AndAByInvitationOne_AreNotListed()
    {
        var shown = Rented(Landlord, "Віньяса");
        var kept = Rented(Landlord, "Хатха");
        kept.SetIncludeInPublicFeed(false);
        var named = Rented(Landlord, "Іменне", byInvitation: true);

        var result = await CalendarAsync(await SeedAsync(shown, kept, named), Landlord);

        Assert.Equal(shown.Id.Value, Assert.Single(result).Id);
    }

    [Fact]
    public async Task TheCalendarOfOneSpace_NeverListsAnotherSpacesRenter()
    {
        var other = Rented(TenantId.New(), "Чужа");
        var mine = Rented(Landlord, "Моя");

        var result = await CalendarAsync(await SeedAsync(other, mine), Landlord);

        Assert.Equal(mine.Id.Value, Assert.Single(result).Id);
    }

    [Fact]
    public void TheMark_IsDerivedFromTheSlot_AndTravelsInTheHostsDto()
    {
        var staying = Rented(Landlord, "Віньяса");
        var moved = Rented(Landlord, "Хатха");
        moved.MoveOnline(Room, Now);

        Assert.False(ScheduleSlotDto.From(staying).NotInHall);
        Assert.True(ScheduleSlotDto.From(moved).NotInHall);
        Assert.Equal(moved.Id.Value, ScheduleSlotDto.From(moved).Id);
    }
}
