// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #9975, DEC-139 — a person hidden everywhere (an account lock) has no class on a public schedule; a cleared one is back unchanged; a projection that is not seeded shows no class at all. Each test pairs the hidden
// teacher's class with another teacher's class in the SAME repository, so a reader that returned nothing for any reason would fail the «other class is still there» half.
public sealed class HiddenActorPublicScheduleTests
{
    private static readonly TenantId Tenant = TenantId.New();
    // Fixed moments, not the wall clock: the window and the class are both in it whatever day the test runs.
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset From = Start.AddDays(-1);
    private static readonly DateTimeOffset To = Start.AddDays(7);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task PublicOpenSlots_LeaveOutTheClassOfAHiddenTeacher_AndKeepTheOthers()
    {
        var world = await WorldAsync();

        var result = await new GetPublicOpenSlotsHandler(world.Slots, world.Instructors, Hidden(world.HiddenActor))
            .HandleAsync(new GetPublicOpenSlotsQuery(From, To), CancellationToken.None);

        Assert.Equal([world.Shown.Id.Value], result.Select(s => s.SlotId));
    }

    [Fact]
    public async Task PublicClassCalendar_LeaveOutTheClassOfAHiddenTeacher_AndKeepTheOthers()
    {
        var world = await WorldAsync();

        var result = await new GetPublicClassCalendarHandler(world.Slots, world.Instructors, new FakeHallRepository(), Hidden(world.HiddenActor))
            .HandleAsync(new GetPublicClassCalendarQuery(Tenant, From, To), _ => Task.FromResult(0), CancellationToken.None);

        Assert.Equal([world.Shown.Id.Value], result.Select(s => s.Id));
    }

    [Fact]
    public async Task AvailableSlots_LeaveOutTheClassOfAHiddenTeacher_AndKeepTheOthers()
    {
        var world = await WorldAsync();

        var result = await new GetAvailableSlotsHandler(world.Slots, world.Instructors, new FakeHallRepository(), Hidden(world.HiddenActor))
            .HandleAsync(new GetAvailableSlotsQuery(Tenant, From, To), _ => Task.FromResult(0), CancellationToken.None);

        Assert.Equal([world.Shown.Id.Value], result.Select(s => s.Id));
    }

    [Fact]
    public async Task ACleared_Teacher_IsBackUnchanged()
    {
        var world = await WorldAsync();

        var result = await new GetPublicOpenSlotsHandler(world.Slots, world.Instructors, new AllVisibleHiddenActors())
            .HandleAsync(new GetPublicOpenSlotsQuery(From, To), CancellationToken.None);

        Assert.Equivalent(new[] { world.Shown.Id.Value, world.Hidden.Id.Value }, result.Select(s => s.SlotId));
    }

    [Fact]
    public async Task AProjectionThatIsNotSeeded_ShowsNoClassAtAll_OnEveryPublicSchedule()
    {
        var world = await WorldAsync();
        var notReady = new FixedHiddenActors(HiddenActorSet.NotReady);

        var open = await new GetPublicOpenSlotsHandler(world.Slots, world.Instructors, notReady)
            .HandleAsync(new GetPublicOpenSlotsQuery(From, To), CancellationToken.None);
        var calendar = await new GetPublicClassCalendarHandler(world.Slots, world.Instructors, new FakeHallRepository(), notReady)
            .HandleAsync(new GetPublicClassCalendarQuery(Tenant, From, To), _ => Task.FromResult(0), CancellationToken.None);
        var available = await new GetAvailableSlotsHandler(world.Slots, world.Instructors, new FakeHallRepository(), notReady)
            .HandleAsync(new GetAvailableSlotsQuery(Tenant, From, To), _ => Task.FromResult(0), CancellationToken.None);

        Assert.Empty(open);
        Assert.Empty(calendar);
        Assert.Empty(available);
    }

    private static ISchedulingHiddenActors Hidden(PlatformActorId actor) => new FixedHiddenActors(new HiddenActorSet(true, [actor]));

    private static async Task<World> WorldAsync()
    {
        var instructors = new FakeStudioInstructorRepository();
        var hiddenActor = PlatformActorId.New();
        var hiddenTeacher = StudioInstructor.Create(Tenant, "Hidden Teacher");
        hiddenTeacher.LinkActor(hiddenActor);
        var shownTeacher = StudioInstructor.Create(Tenant, "Shown Teacher");
        shownTeacher.LinkActor(PlatformActorId.New());
        await instructors.AddAsync(hiddenTeacher, CancellationToken.None);
        await instructors.AddAsync(shownTeacher, CancellationToken.None);

        var slots = new FakeScheduleSlotRepository();
        var hidden = Open("Hidden class", hiddenTeacher.Id);
        var shown = Open("Shown class", shownTeacher.Id);
        await slots.AddAsync(hidden, CancellationToken.None);
        await slots.AddAsync(shown, CancellationToken.None);
        return new World(slots, instructors, hiddenActor, hidden, shown);
    }

    private static ScheduleSlot Open(string title, StudioInstructorId instructor)
    {
        var slot = ScheduleSlot.Create(Tenant, title, new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", Space, instructor);
        slot.OpenBooking();
        return slot;
    }

    private sealed record World(FakeScheduleSlotRepository Slots, FakeStudioInstructorRepository Instructors, PlatformActorId HiddenActor, ScheduleSlot Hidden, ScheduleSlot Shown);
}
