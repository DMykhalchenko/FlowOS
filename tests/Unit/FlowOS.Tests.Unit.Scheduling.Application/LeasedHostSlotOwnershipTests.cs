using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #4626 / DEC-094 rule 2 — the write the whole HostLease slice exists to enable: a practitioner holding a
// live grant creates a class that is THEIRS, and everyone else creates the studio's. This is the seam
// #4543 opened (ScheduleSlot.Create's ownedBy) finally being driven by something.
public sealed class LeasedHostSlotOwnershipTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    private static async Task<(FakeScheduleSlotRepository Repo, FakeHallRepository Halls, HallId HallId)> SeedAsync()
    {
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Default Studio Space", 100);
        await halls.AddAsync(hall, CancellationToken.None);
        return (new FakeScheduleSlotRepository(), halls, hall.Id);
    }

    private static LeasedHostGrant Grant(HallId? hallId, DateTimeOffset from, DateTimeOffset to) =>
        LeasedHostGrant.Project(Guid.NewGuid(), Tenant, Teacher, hallId, rateKopecks: 50_000, from, to, DateTimeOffset.UtcNow);

    private static async Task<ScheduleSlot> CreateAsync(
        FakeScheduleSlotRepository repo,
        FakeHallRepository halls,
        FakeLeasedHostGrantRepository grants,
        PlatformActorId? actorId)
    {
        var handler = new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), grants);
        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Morning Flow", Start, End, 10, "Hatha", CreatedByActorId: actorId),
            CancellationToken.None);

        return await repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None)
            ?? throw new InvalidOperationException("slot not persisted");
    }

    [Fact]
    public async Task APractitionerWithALiveGrant_OwnsTheSlotTheyCreate()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(Grant(hallId, Start.AddDays(-1), Start.AddDays(30)));

        var slot = await CreateAsync(repo, halls, grants, Teacher);

        Assert.Equal(SlotOwner.Practitioner(Teacher), slot.Owner);
    }

    // A grant over the whole venue authorises the studio's default space too.
    [Fact]
    public async Task AGrantWithNoHall_OwnsTheSlotAsWell()
    {
        var (repo, halls, _) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(Grant(hallId: null, Start.AddDays(-1), Start.AddDays(30)));

        var slot = await CreateAsync(repo, halls, grants, Teacher);

        Assert.Equal(SlotOwner.Practitioner(Teacher), slot.Owner);
    }

    // The default is unchanged and cannot be taken away by accident: a studio host has an actor id too,
    // and naming it is not a claim of ownership.
    [Fact]
    public async Task AnActorWithNoGrant_LeavesTheSlotWithTheStudio()
    {
        var (repo, halls, _) = await SeedAsync();

        var slot = await CreateAsync(repo, halls, new FakeLeasedHostGrantRepository(), Teacher);

        Assert.Equal(SlotOwner.Studio(Tenant), slot.Owner);
    }

    [Fact]
    public async Task NoActorAtAll_LeavesTheSlotWithTheStudio()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(Grant(hallId, Start.AddDays(-1), Start.AddDays(30)));

        var slot = await CreateAsync(repo, halls, grants, actorId: null);

        Assert.Equal(SlotOwner.Studio(Tenant), slot.Owner);
    }

    // Expiry is read at create time, not swept: a grant whose window has closed authorises nothing, and
    // no background job had to write that down (DEC-098).
    [Fact]
    public async Task AnExpiredGrant_LeavesTheSlotWithTheStudio()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(Grant(hallId, Start.AddDays(-30), Start.AddDays(-1)));

        var slot = await CreateAsync(repo, halls, grants, Teacher);

        Assert.Equal(SlotOwner.Studio(Tenant), slot.Owner);
    }

    [Fact]
    public async Task AGrantThatHasNotStarted_LeavesTheSlotWithTheStudio()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(Grant(hallId, Start.AddDays(10), Start.AddDays(40)));

        var slot = await CreateAsync(repo, halls, grants, Teacher);

        Assert.Equal(SlotOwner.Studio(Tenant), slot.Owner);
    }

    // A grant for a DIFFERENT hall of the same studio does not authorise this one — scoping to a hall is
    // the reason the field exists (DEC-098).
    [Fact]
    public async Task AGrantForAnotherHall_LeavesTheSlotWithTheStudio()
    {
        var (repo, halls, _) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(Grant(HallId.New(), Start.AddDays(-1), Start.AddDays(30)));

        var slot = await CreateAsync(repo, halls, grants, Teacher);

        Assert.Equal(SlotOwner.Studio(Tenant), slot.Owner);
    }

    // Another studio's grant to the same teacher is not a grant here. The repository is keyed on both,
    // and this is what stops one venue's lease reading as authorisation everywhere.
    [Fact]
    public async Task AGrantFromAnotherStudio_LeavesTheSlotWithThisStudio()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), TenantId.New(), Teacher, hallId, rateKopecks: 50_000, Start.AddDays(-1), Start.AddDays(30), DateTimeOffset.UtcNow));

        var slot = await CreateAsync(repo, halls, grants, Teacher);

        Assert.Equal(SlotOwner.Studio(Tenant), slot.Owner);
    }
}
