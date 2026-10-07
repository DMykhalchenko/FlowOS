using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #6978 / DEC-163 slice 5b — an online recurring template: created and materialised only under Pro.
public sealed class OnlineRecurringScheduleHandlerTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset From = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static CreateRecurringScheduleCommand OnlineCommand(HallId? hall = null) =>
        new(Studio, "Yoga online", "Hatha", 12, null, DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.FromHours(1),
            hall, ClassFormat.Online, Room);

    private static async Task<Guid> SeedOnlineTemplateAsync(FakeRecurringScheduleRepository templates) =>
        (await new CreateRecurringScheduleHandler(templates, new FakeHallRepository(), new FakeProEntitlementQuery(studioIsPro: true))
            .HandleAsync(OnlineCommand(), CancellationToken.None)).ScheduleId;

    private static MaterialiseRecurringSlotsHandler Materialiser(
        FakeRecurringScheduleRepository templates, FakeScheduleSlotRepository slots, FakeProEntitlementQuery? pro) =>
        new(templates, slots, pro);

    private static MaterialiseRecurringSlotsCommand Month(Guid scheduleId) =>
        new(Studio, new RecurringScheduleId(scheduleId), From, From.AddDays(28), "Europe/Kyiv");

    [Fact]
    public async Task CreateOnline_ForProStudio_PersistsWithoutResolvingAnySpace()
    {
        var templates = new FakeRecurringScheduleRepository();

        // No hall is seeded: an in-person create would throw schedule.studio_has_no_space.
        var id = await SeedOnlineTemplateAsync(templates);

        var stored = await templates.FindAsync(new RecurringScheduleId(id), Studio, CancellationToken.None);
        Assert.Equal(ClassFormat.Online, stored!.Format);
        Assert.Null(stored.HallId);
        Assert.Equal(Room, stored.MeetingLink!.Value.Value);
    }

    [Fact]
    public async Task CreateOnline_ForStudioWithoutPro_IsRefusedAndNothingIsPersisted()
    {
        var templates = new FakeRecurringScheduleRepository();
        var handler = new CreateRecurringScheduleHandler(templates, new FakeHallRepository(), new FakeProEntitlementQuery(studioIsPro: false));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(OnlineCommand(), CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
        Assert.False(await templates.ExistsForInstructorAsync(Studio, new StudioInstructorId(Guid.Empty), CancellationToken.None));
    }

    [Fact]
    public async Task CreateOnline_FailsClosedWhenNoEntitlementQueryIsWired()
    {
        var handler = new CreateRecurringScheduleHandler(new FakeRecurringScheduleRepository(), new FakeHallRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(OnlineCommand(), CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
    }

    [Fact]
    public async Task CreateOnline_AsksTheTemplatesOwnerStudioAndNobodyElse()
    {
        var pro = new FakeProEntitlementQuery(studioIsPro: true);

        await new CreateRecurringScheduleHandler(new FakeRecurringScheduleRepository(), new FakeHallRepository(), pro)
            .HandleAsync(OnlineCommand(), CancellationToken.None);

        Assert.Equal([Studio], pro.StudiosAsked);
        Assert.Empty(pro.ActorsAsked);
    }

    [Fact]
    public async Task CreateOnline_NamingAHall_IsRefusedRatherThanDropped()
    {
        var handler = new CreateRecurringScheduleHandler(new FakeRecurringScheduleRepository(), new FakeHallRepository(), new FakeProEntitlementQuery(studioIsPro: true));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(OnlineCommand(HallId.New()), CancellationToken.None));

        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    [Fact]
    public async Task CreateInPerson_NeverAsksTheEntitlementQuery()
    {
        var halls = new FakeHallRepository();
        var pro = new FakeProEntitlementQuery();
        var hall = HallId.New();

        await new CreateRecurringScheduleHandler(new FakeRecurringScheduleRepository(), halls, pro).HandleAsync(
            new CreateRecurringScheduleCommand(Studio, "Yoga", "Hatha", 12, null, DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.FromHours(1), hall),
            CancellationToken.None);

        Assert.Empty(pro.StudiosAsked);
    }

    [Fact]
    public async Task Materialise_ForProStudio_MintsOnlineOccurrencesWithTheOneLinkAndNoHall()
    {
        var templates = new FakeRecurringScheduleRepository();
        var slots = new FakeScheduleSlotRepository();
        var id = await SeedOnlineTemplateAsync(templates);

        var result = await Materialiser(templates, slots, new FakeProEntitlementQuery(studioIsPro: true)).HandleAsync(Month(id), CancellationToken.None);

        Assert.Equal(4, result.SlotCount);
        foreach (var slotId in result.SlotIds)
        {
            var slot = await slots.FindAsync(new ScheduleSlotId(slotId), Studio, CancellationToken.None);
            Assert.Equal(ClassFormat.Online, slot!.Format);
            Assert.Equal(Room, slot.MeetingLink!.Value.Value);
            Assert.Null(slot.HallId);
            Assert.Equal(ScheduleEventType.Series, slot.EventType);
        }
    }

    [Fact]
    public async Task Materialise_AfterProLapses_IsRefusedAndMintsNothing()
    {
        var templates = new FakeRecurringScheduleRepository();
        var slots = new FakeScheduleSlotRepository();
        var id = await SeedOnlineTemplateAsync(templates);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Materialiser(templates, slots, new FakeProEntitlementQuery(studioIsPro: false)).HandleAsync(Month(id), CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
        Assert.Empty(await slots.GetByTenantAsync(Studio, 0, 50, CancellationToken.None));
    }

    [Fact]
    public async Task Materialise_OnlineTemplateWithNoEntitlementQuery_FailsClosed()
    {
        var templates = new FakeRecurringScheduleRepository();
        var id = await SeedOnlineTemplateAsync(templates);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Materialiser(templates, new FakeScheduleSlotRepository(), pro: null).HandleAsync(Month(id), CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
    }

    [Fact]
    public async Task Materialise_PractitionerOwnedOnlineTemplate_AsksThePractitionerNotTheStudio()
    {
        var actor = PlatformActorId.New();
        var template = RecurringSchedule.Create(Studio, "Yoga online", "Hatha", 12, null, DayOfWeek.Monday,
            TimeSpan.FromHours(9), TimeSpan.FromHours(1), hallId: null, SlotOwner.Practitioner(actor),
            ClassFormat.Online, Room);
        var templates = new FakeRecurringScheduleRepository();
        await templates.AddAsync(template, CancellationToken.None);
        var pro = new FakeProEntitlementQuery(studioIsPro: true, actorIsPro: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Materialiser(templates, new FakeScheduleSlotRepository(), pro).HandleAsync(Month(template.Id.Value), CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
        Assert.Equal([actor], pro.ActorsAsked);
        Assert.Empty(pro.StudiosAsked);
    }

    [Fact]
    public async Task Materialise_InPersonTemplate_NeverAsksTheEntitlementQuery()
    {
        var templates = new FakeRecurringScheduleRepository();
        var slots = new FakeScheduleSlotRepository();
        var pro = new FakeProEntitlementQuery();
        var create = await new CreateRecurringScheduleHandler(templates, new FakeHallRepository(), pro).HandleAsync(
            new CreateRecurringScheduleCommand(Studio, "Yoga", "Hatha", 12, null, DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.FromHours(1), HallId.New()),
            CancellationToken.None);

        var result = await Materialiser(templates, slots, pro).HandleAsync(Month(create.ScheduleId), CancellationToken.None);

        Assert.Equal(4, result.SlotCount);
        Assert.Empty(pro.StudiosAsked);
    }
}
