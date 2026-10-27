// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D16-R6 / DEC-380 — «Свій розклад має пріоритет», OFF: a confirmed rental closes its window to the STUDIO's own class. The port answers whether the window is closed;
// what these tests pin is WHO is asked (only a studio-owned class in a hall) and that the refusal carries the typed key and writes nothing.
public sealed class HallRentalClosureTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    // A fixed instant far ahead: these tests are about who is asked, not about the clock, and a slot in the past is refused by the domain.
    private static readonly DateTimeOffset Start = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    private sealed class Closure(bool closed) : IHallRentalClosure
    {
        public int Asked { get; private set; }

        public Task<bool> IsClosedByRentalAsync(TenantId studioTenantId, HallId hallId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(closed);
        }
    }

    private static async Task<(FakeScheduleSlotRepository Repo, FakeHallRepository Halls, HallId HallId)> SeedAsync()
    {
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio space", 100);
        await halls.AddAsync(hall, CancellationToken.None);
        return (new FakeScheduleSlotRepository(), halls, hall.Id);
    }

    private static CreateScheduleSlotHandler Handler(FakeScheduleSlotRepository repo, FakeHallRepository halls, FakeLeasedHostGrantRepository grants, IHallRentalClosure? closure) =>
        new(repo, halls, new FakeDisciplineTaxonomyReader(), grants, closure: closure);

    private static CreateScheduleSlotCommand Command(PlatformActorId? actor = null) =>
        new(Tenant, "Morning Flow", Start, End, 10, "Hatha", CreatedByActorId: actor);

    [Fact]
    public async Task AStudioClassInAClosedWindow_IsRefusedWithTheTypedKey_AndWritesNothing()
    {
        var (repo, halls, _) = await SeedAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, halls, new FakeLeasedHostGrantRepository(), new Closure(closed: true)).HandleAsync(Command(), CancellationToken.None));

        Assert.Equal("schedule.window_rented", ex.Message);
        Assert.Empty(await repo.GetOverlappingAsync(Tenant, Start.AddDays(-1), End.AddDays(1), null, null, null, CancellationToken.None));
    }

    [Fact]
    public async Task AStudioClassInAnOpenWindow_IsCreated()
    {
        var (repo, halls, _) = await SeedAsync();
        var closure = new Closure(closed: false);

        var dto = await Handler(repo, halls, new FakeLeasedHostGrantRepository(), closure).HandleAsync(Command(), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, dto.Id);
        Assert.Equal(1, closure.Asked);
    }

    // The renter's own class, inside the window they rented, is THEIRS (a hall-scoped lease) and is written whatever the setting says — and the port is not even asked.
    [Fact]
    public async Task AClassOfTheTeacherWhoRentedTheWindow_IsNeverClosedOut()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(LeasedHostGrant.Project(Guid.NewGuid(), Tenant, Teacher, hallId, rateKopecks: 0, new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var closure = new Closure(closed: true);

        var dto = await Handler(repo, halls, grants, closure).HandleAsync(Command(Teacher), CancellationToken.None);

        var slot = await repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(SlotOwner.Practitioner(Teacher), slot!.Owner);
        Assert.Equal(0, closure.Asked);
    }

    // A title edit of a class that already sits in the window must still save when the window was rented out afterwards; only a MOVE takes a window.
    [Fact]
    public async Task EditingTheTitle_OfAClassAlreadyInTheWindow_Saves_ButMovingItIntoAClosedWindowIsRefused()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var slot = ScheduleSlot.Create(Tenant, "Original", new TimeRange(Start, End), 10, "Hatha", hallId);
        await repo.AddAsync(slot, CancellationToken.None);
        var closure = new Closure(closed: true);
        var handler = new UpdateScheduleSlotHandler(
            repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(), closure: closure);

        var dto = await handler.HandleAsync(new UpdateScheduleSlotCommand(Tenant, slot.Id, "Retitled", Start, End, 10, "Hatha", HallId: hallId), CancellationToken.None);
        Assert.Equal("Retitled", dto.Title);
        Assert.Equal(0, closure.Asked);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new UpdateScheduleSlotCommand(Tenant, slot.Id, "Retitled", Start.AddDays(1), End.AddDays(1), 10, "Hatha", HallId: hallId), CancellationToken.None));
        Assert.Equal("schedule.window_rented", ex.Message);
    }

    // Every occurrence is asked, like the availability: a rental confirmed for a later week closes that week.
    [Fact]
    public async Task ASeries_IsRefused_WhenAnOccurrenceFallsInAClosedWindow()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var handler = new CreateSlotSeriesHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), closure: new Closure(closed: true));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, "Hatha", Start, End, 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 3, HallId: hallId),
            CancellationToken.None));

        Assert.Equal("schedule.window_rented", ex.Message);
    }

    // A handler built without the port (the seed scenarios) asks nothing, as it never did.
    [Fact]
    public async Task WithoutThePort_NothingIsAsked_AndTheClassIsCreated()
    {
        var (repo, halls, _) = await SeedAsync();

        var dto = await Handler(repo, halls, new FakeLeasedHostGrantRepository(), closure: null).HandleAsync(Command(), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, dto.Id);
    }
}
