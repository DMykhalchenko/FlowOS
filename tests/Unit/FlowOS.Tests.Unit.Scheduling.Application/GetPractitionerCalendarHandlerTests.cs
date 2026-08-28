using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class GetPractitionerCalendarHandlerTests
{
    private static readonly TenantId TenantA = TenantId.New();
    private static readonly TenantId TenantB = TenantId.New();

    // #2534 — every class has a space; the handler resolves the studio's default one when the command
    // names none. Both tenants in this test are real studios, so both have one.
    private static async Task<FakeHallRepository> SeededSpacesAsync()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(TenantA, "Простір студії", 100), CancellationToken.None);
        await halls.AddAsync(Hall.Create(TenantB, "Простір студії", 100), CancellationToken.None);
        return halls;
    }
    // Anchor to noon UTC so slots placed at +1h and +3h always fall on the same calendar day.
    // Fixed to noon UTC to prevent midnight-boundary flakiness when UtcNow crosses into the next day.
    // Tomorrow, not today (#3351): these slots go through the real CreateScheduleSlotHandler, which now
    // refuses a past start — "today at noon" is already past for any test run after ~noon UTC.
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.Date.AddDays(1).AddHours(12);

    [Fact]
    public async Task GetPractitionerCalendar_NoTenants_ReturnsEmpty()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new GetPractitionerCalendarHandler(repo);

        var result = await handler.HandleAsync(
            new GetPractitionerCalendarQuery([], Now.AddDays(-1), Now.AddDays(7)),
            CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetPractitionerCalendar_WithOpenSlots_GroupsByDay()
    {
        var repo = new FakeScheduleSlotRepository();
        var create = new CreateScheduleSlotHandler(repo, await SeededSpacesAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());
        var open = new OpenSlotForBookingHandler(repo);

        var slotA = await create.HandleAsync(
            new CreateScheduleSlotCommand(TenantA, "Morning Flow", Now.AddHours(1), Now.AddHours(2), 10, "Hatha"),
            CancellationToken.None);

        var slotB = await create.HandleAsync(
            new CreateScheduleSlotCommand(TenantB, "Evening Yin", Now.AddHours(3), Now.AddHours(4), 8, "Yin"),
            CancellationToken.None);

        await open.HandleAsync(new OpenSlotForBookingCommand(TenantA, new(slotA.Id)), CancellationToken.None);
        await open.HandleAsync(new OpenSlotForBookingCommand(TenantB, new(slotB.Id)), CancellationToken.None);

        var handler = new GetPractitionerCalendarHandler(repo);
        var result = await handler.HandleAsync(
            new GetPractitionerCalendarQuery([TenantA, TenantB], Now, Now.AddDays(1)),
            CancellationToken.None);

        Assert.Single(result);
        var day = result[0];
        Assert.Equal(2, day.Slots.Count);
        Assert.Contains(day.Slots, s => s.StudioTenantId == TenantA.Value);
        Assert.Contains(day.Slots, s => s.StudioTenantId == TenantB.Value);
    }

    [Fact]
    public async Task GetPractitionerCalendar_DraftSlotsExcluded()
    {
        var repo = new FakeScheduleSlotRepository();
        var create = new CreateScheduleSlotHandler(repo, await SeededSpacesAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        // #3659 (owner ruling, variant 3) — create now opens for booking by default, so this test's
        // whole premise (a Draft slot) requires the explicit opt-out.
        await create.HandleAsync(
            new CreateScheduleSlotCommand(TenantA, "Draft Session", Now.AddHours(1), Now.AddHours(2), 5, "Hatha", OpenForBooking: false),
            CancellationToken.None);

        var handler = new GetPractitionerCalendarHandler(repo);
        var result = await handler.HandleAsync(
            new GetPractitionerCalendarQuery([TenantA], Now, Now.AddDays(1)),
            CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetPractitionerCalendar_OnlyIncludesRequestedTenants()
    {
        var repo = new FakeScheduleSlotRepository();
        var create = new CreateScheduleSlotHandler(repo, await SeededSpacesAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());
        var open = new OpenSlotForBookingHandler(repo);

        var slotA = await create.HandleAsync(
            new CreateScheduleSlotCommand(TenantA, "Studio A", Now.AddHours(1), Now.AddHours(2), 5, "Hatha"),
            CancellationToken.None);

        await create.HandleAsync(
            new CreateScheduleSlotCommand(TenantB, "Studio B", Now.AddHours(1), Now.AddHours(2), 5, "Hatha"),
            CancellationToken.None);

        await open.HandleAsync(new OpenSlotForBookingCommand(TenantA, new(slotA.Id)), CancellationToken.None);

        var handler = new GetPractitionerCalendarHandler(repo);
        var result = await handler.HandleAsync(
            new GetPractitionerCalendarQuery([TenantA], Now, Now.AddDays(1)),
            CancellationToken.None);

        Assert.Single(result);
        Assert.All(result.SelectMany(d => d.Slots), s => Assert.Equal(TenantA.Value, s.StudioTenantId));
    }
}
