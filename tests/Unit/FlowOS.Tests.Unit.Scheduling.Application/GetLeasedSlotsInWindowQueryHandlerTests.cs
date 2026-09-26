using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #6328 — the classes a lease was used for: owned by the grantee, in the landlord's tenant and the leased
// hall, starting inside [From, To), never cancelled.
public sealed class GetLeasedSlotsInWindowQueryHandlerTests
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly TenantId OtherStudio = TenantId.New();
    private static readonly DateTimeOffset From = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly HallId Leased = HallId.New();
    private static readonly HallId OtherHall = HallId.New();
    private static readonly PlatformActorId Grantee = new(Guid.NewGuid());

    private static TimeRange At(DateTimeOffset start) => new(start, start.AddHours(1));

    private static ScheduleSlot Owned(string title, DateTimeOffset start, HallId? hall = null, TenantId? tenant = null, PlatformActorId? owner = null) =>
        ScheduleSlot.CreateHistoricalFixture(tenant ?? Landlord, title, At(start), 10, "Hatha", hall ?? Leased,
            ownedBy: SlotOwner.Practitioner(owner ?? Grantee));

    private static async Task<IReadOnlyList<ScheduleSlotDto>> RunAsync(Guid? hallId, params ScheduleSlot[] slots)
    {
        var repository = new FakeScheduleSlotRepository();
        foreach (var slot in slots)
            await repository.AddAsync(slot, CancellationToken.None);

        return await new GetLeasedSlotsInWindowQueryHandler(repository)
            .HandleAsync(new GetLeasedSlotsInWindowQuery(Landlord, Grantee, hallId, From, To), CancellationToken.None);
    }

    [Fact]
    public async Task Handle_ReturnsOnlyTheGranteesClassesInTheLeasedHallAndWindow_Ascending()
    {
        var later = Owned("Later", From.AddDays(9));
        var first = Owned("First", From.AddDays(2));
        var cancelled = Owned("Cancelled", From.AddDays(3));
        cancelled.Cancel("studio.closed", From);
        var studioOwn = ScheduleSlot.CreateHistoricalFixture(Landlord, "Studio Own", At(From.AddDays(4)), 10, "Hatha", Leased);
        var anotherTeacher = Owned("Another Teacher", From.AddDays(5), owner: new PlatformActorId(Guid.NewGuid()));
        var otherHall = Owned("Other Hall", From.AddDays(6), hall: OtherHall);
        var otherStudio = Owned("Other Studio", From.AddDays(7), tenant: OtherStudio);
        var before = Owned("Before", From.AddDays(-1));

        var result = await RunAsync(Leased.Value, later, first, cancelled, studioOwn, anotherTeacher, otherHall, otherStudio, before);

        Assert.Equal(["First", "Later"], result.Select(r => r.Title).ToList());
    }

    [Fact]
    public async Task Handle_WholeStudioLease_ListsEveryHall()
    {
        var result = await RunAsync(null, Owned("Leased Hall", From.AddDays(1)), Owned("Other Hall", From.AddDays(2), hall: OtherHall));

        Assert.Equal(["Leased Hall", "Other Hall"], result.Select(r => r.Title).ToList());
    }

    [Fact]
    public async Task Handle_WindowEndIsExclusive_LikeAuthorisesAt()
    {
        var result = await RunAsync(Leased.Value, Owned("At Start", From), Owned("At End", To));

        Assert.Equal("At Start", Assert.Single(result).Title);
    }
}
