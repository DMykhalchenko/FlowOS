using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// DEC-229 item 4 / #7346 — a studio's class at an address, with no hall.
public sealed class CreateScheduleSlotAtAddressTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new DateTimeOffset(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddMinutes(90);

    private static async Task<(FakeScheduleSlotRepository Repo, CreateScheduleSlotHandler Handler)> SeedAsync()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Tenant, "Small hall", 5), CancellationToken.None);
        var repo = new FakeScheduleSlotRepository();
        return (repo, new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), new FakeProEntitlementQuery(studioIsPro: true)));
    }

    [Fact]
    public async Task AStudioClass_AtAnAddressWithNoHall_IsCreated_WithoutBeingBoundedByAHallCapacity()
    {
        var (repo, handler) = await SeedAsync();

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Практика в парку", Start, End, 40, "yoga", Location: "Парк Шевченка, Київ"), CancellationToken.None);

        var slot = await repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None);
        Assert.Null(slot!.HallId);
        Assert.Equal(Tenant, slot.TenantId);
        Assert.Equal("Парк Шевченка, Київ", slot.Location);
        Assert.Equal(40, slot.Capacity);
    }

    [Fact]
    public async Task AStudioClass_WithOnlyCoordinates_IsAlsoAPlace()
    {
        var (repo, handler) = await SeedAsync();

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Практика", Start, End, 10, "yoga", GeoLocation: GeoCoordinates.Create(50.45, 30.52)), CancellationToken.None);

        var slot = await repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None);
        Assert.Null(slot!.HallId);
        Assert.NotNull(slot.GeoLocation);
    }

    [Fact]
    public async Task AStudioClass_WithNoHallAndNoAddress_StillFallsBackToTheStudiosOwnHall()
    {
        var (repo, handler) = await SeedAsync();

        var dto = await handler.HandleAsync(new CreateScheduleSlotCommand(Tenant, "Практика", Start, End, 5, "yoga"), CancellationToken.None);

        var slot = await repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None);
        Assert.NotNull(slot!.HallId);
    }

    [Fact]
    public async Task AHallStillBoundsCapacity_WhenOneIsNamed()
    {
        var (_, handler) = await SeedAsync();

        var key = (await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Практика", Start, End, 40, "yoga"), CancellationToken.None))).Message;

        Assert.Equal("schedule.slot_capacity_exceeds_hall", key);
    }

    [Fact]
    public async Task AHybridClass_AtAnAddress_CarriesItsPlaceAndItsLink()
    {
        var (repo, handler) = await SeedAsync();

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Гібрид", Start, End, 10, "yoga", Location: "вул. Хрещатик 1", Format: ClassFormat.Hybrid, MeetingLink: "https://meet.google.com/abc-defg-hij"),
            CancellationToken.None);

        var slot = await repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None);
        Assert.Null(slot!.HallId);
        Assert.Equal(ClassFormat.Hybrid, slot.Format);
        Assert.NotNull(slot.MeetingLink);
        Assert.Equal("вул. Хрещатик 1", slot.Location);
    }

    // DEC-163 — the room link never travels in an event or a shared DTO; a hybrid class at an address is no exception.
    [Fact]
    public async Task AHybridClass_AtAnAddress_NeverCarriesItsLinkInTheDtoOrTheEvents()
    {
        var (repo, handler) = await SeedAsync();
        const string link = "https://meet.google.com/abc-defg-hij";

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Гібрид", Start, End, 10, "yoga", Location: "вул. Хрещатик 1", Format: ClassFormat.Hybrid, MeetingLink: link),
            CancellationToken.None);

        var slot = await repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None);
        Assert.DoesNotContain(link, System.Text.Json.JsonSerializer.Serialize(dto));
        Assert.All(slot!.DomainEvents, e => Assert.DoesNotContain(link, System.Text.Json.JsonSerializer.Serialize(e, e.GetType())));
    }

    [Fact]
    public async Task AnOnlineClass_WithAnAddress_IsStillRefused()
    {
        var (_, handler) = await SeedAsync();

        var key = (await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Онлайн", Start, End, 10, "yoga", Location: "вул. Хрещатик 1", Format: ClassFormat.Online, MeetingLink: "https://meet.google.com/abc-defg-hij"),
            CancellationToken.None))).Message;

        Assert.Equal("schedule.online_class_has_no_venue", key);
    }

    [Fact]
    public void TheDefaultFormat_IsInPersonWithAHall_AndOnlineWithout()
    {
        Assert.Equal(ClassFormat.InPerson, ClassFormatDefault.ForPlace(HallId.New()));
        Assert.Equal(ClassFormat.Online, ClassFormatDefault.ForPlace(null));
    }
}
