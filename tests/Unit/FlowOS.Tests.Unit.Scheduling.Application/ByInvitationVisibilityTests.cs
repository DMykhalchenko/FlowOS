// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #6765 — a by-invitation session (ScheduleSlot.ByInvitation, INV-SCH-007) is in no public reader. Every
// test pairs it with an open individual slot of the same tenant and instructor, so a reader that returned
// nothing at all would fail too.
public sealed class ByInvitationVisibilityTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddHours(2);
    private static readonly DateTimeOffset From = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow.AddDays(7);
    private static readonly HallId Space = HallId.New();

    private static ScheduleSlot Individual(TenantId tenant, bool byInvitation, StudioInstructorId? instructor = null)
    {
        var slot = ScheduleSlot.Create(
            tenant, byInvitation ? "Named" : "Open", new TimeRange(Start, Start.AddHours(1)), 1, "Hatha", Space,
            instructor, eventType: ScheduleEventType.Individual, byInvitation: byInvitation);
        slot.OpenBooking();
        return slot;
    }

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Named, ScheduleSlot Open)> SeedAsync(
        StudioInstructorId? instructor = null)
    {
        var repo = new FakeScheduleSlotRepository();
        var named = Individual(Tenant, byInvitation: true, instructor);
        var open = Individual(Tenant, byInvitation: false, instructor);
        await repo.AddAsync(named, CancellationToken.None);
        await repo.AddAsync(open, CancellationToken.None);
        return (repo, named, open);
    }

    // #6767 — every reader that feeds a row, a card or a sheet carries the slot's event type, so the UI can say
    // «Індивідуальне» instead of drawing a meter for one seat. Each is paired with a GROUP slot of the same tenant
    // in the same repository: a projection that hard-coded "Individual" (or dropped the field) would fail one half.
    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Individual, ScheduleSlot Group)> SeedMixedAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var individual = Individual(Tenant, byInvitation: false);
        var group = ScheduleSlot.Create(Tenant, "Group", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", Space);
        group.OpenBooking();
        await repo.AddAsync(individual, CancellationToken.None);
        await repo.AddAsync(group, CancellationToken.None);
        return (repo, individual, group);
    }

    [Fact]
    public async Task PublicOpenSlots_CarryTheEventType()
    {
        var (repo, individual, group) = await SeedMixedAsync();

        var result = await new GetPublicOpenSlotsHandler(repo, new FakeStudioInstructorRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetPublicOpenSlotsQuery(From, To), CancellationToken.None);

        Assert.Equal("Individual", result.Single(s => s.SlotId == individual.Id.Value).EventType);
        Assert.Equal("Class", result.Single(s => s.SlotId == group.Id.Value).EventType);
    }

    [Fact]
    public async Task PublicClassCalendar_CarriesTheEventType()
    {
        var (repo, individual, group) = await SeedMixedAsync();

        var result = await new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetPublicClassCalendarQuery(Tenant, From, To), _ => Task.FromResult(0), CancellationToken.None);

        Assert.Equal("Individual", result.Single(s => s.Id == individual.Id.Value).EventType);
        Assert.Equal("Class", result.Single(s => s.Id == group.Id.Value).EventType);
    }

    [Fact]
    public async Task EventDetail_CarriesTheEventType()
    {
        var (repo, individual, group) = await SeedMixedAsync();
        var handler = new GetEventDetailHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository());

        Assert.Equal("Individual", (await handler.HandleAsync(new GetEventDetailQuery(individual.Id), CancellationToken.None))!.EventType);
        Assert.Equal("Class", (await handler.HandleAsync(new GetEventDetailQuery(group.Id), CancellationToken.None))!.EventType);
    }

    [Fact]
    public async Task SlotsByIds_CarryTheEventType()
    {
        var (repo, individual, group) = await SeedMixedAsync();

        var result = await new GetSlotsByIdsQueryHandler(repo)
            .HandleAsync(new GetSlotsByIdsQuery(Tenant, [individual.Id.Value, group.Id.Value]), CancellationToken.None);

        Assert.Equal("Individual", result.Single(s => s.Id == individual.Id.Value).EventType);
        Assert.Equal("Class", result.Single(s => s.Id == group.Id.Value).EventType);
    }

    [Fact]
    public async Task PublicOpenSlots_ReturnOnlyTheOpenOne()
    {
        var (repo, _, open) = await SeedAsync();

        var result = await new GetPublicOpenSlotsHandler(repo, new FakeStudioInstructorRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetPublicOpenSlotsQuery(From, To), CancellationToken.None);

        Assert.Equal(open.Id.Value, Assert.Single(result).SlotId);
    }

    [Fact]
    public async Task AvailableSlots_ReturnOnlyTheOpenOne()
    {
        var (repo, _, open) = await SeedAsync();

        var result = await new GetAvailableSlotsHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetAvailableSlotsQuery(Tenant, From, To), _ => Task.FromResult(0), CancellationToken.None);

        Assert.Equal(open.Id.Value, Assert.Single(result).Id);
    }

    [Fact]
    public async Task PublicClassCalendar_ReturnsOnlyTheOpenOne()
    {
        var (repo, _, open) = await SeedAsync();

        var result = await new GetPublicClassCalendarHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetPublicClassCalendarQuery(Tenant, From, To), _ => Task.FromResult(0), CancellationToken.None);

        Assert.Equal(open.Id.Value, Assert.Single(result).Id);
    }

    [Fact]
    public async Task CalendarProjection_HidesItByDefault_AndShowsItToStaff()
    {
        var (repo, named, open) = await SeedAsync();
        var handler = new GetCalendarProjectionHandler(repo);

        var publicView = await handler.HandleAsync(new GetCalendarProjectionQuery(Tenant, From, To), CancellationToken.None);
        var staffView = await handler.HandleAsync(
            new GetCalendarProjectionQuery(Tenant, From, To, IncludeByInvitation: true), CancellationToken.None);

        Assert.Equal(open.Id.Value, Assert.Single(publicView.SelectMany(d => d.Slots)).Id);
        Assert.Equal(
            new[] { named.Id.Value, open.Id.Value }.Order(),
            staffView.SelectMany(d => d.Slots).Select(s => s.Id).Order());
    }

    [Fact]
    public async Task StudentFeed_OfAFollowedTeacher_ReturnsOnlyTheOpenOne()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Tenant, "Олена");
        instructor.LinkActor(teacher);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);
        var (repo, _, open) = await SeedAsync(instructor.Id);

        var result = await new GetStudentFeedHandler(instructors, repo)
            .HandleAsync(new GetStudentFeedQuery([teacher], From, To), CancellationToken.None);

        Assert.Equal(open.Id.Value, Assert.Single(result).Id);
    }

    [Fact]
    public async Task PublicIcalFeed_ReturnsOnlyTheOpenOne()
    {
        var (repo, _, open) = await SeedAsync();

        var result = await new GetPublishedSessionsForFeedHandler(repo, NullLogger<GetPublishedSessionsForFeedHandler>.Instance)
            .HandleAsync(new GetPublishedSessionsForFeedQuery([Tenant], From, To), CancellationToken.None);

        Assert.Equal(open.Id.Value, Assert.Single(result).Id);
    }

    // Tenant isolation: another studio's open slot never answers for this studio, and this studio's
    // by-invitation slot does not make it "a studio with open classes" in the public directory.
    [Fact]
    public async Task AStudioWithOnlyAByInvitationSlot_IsNotListedAsHavingOpenClasses()
    {
        var other = TenantId.New();
        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(Individual(Tenant, byInvitation: true), CancellationToken.None);
        await repo.AddAsync(Individual(other, byInvitation: false), CancellationToken.None);

        var listed = await repo.ListTenantIdsWithBookingOpenSlotAsync([Tenant, other], From, To, CancellationToken.None);
        var forThisStudio = await new GetAvailableSlotsHandler(repo, new FakeStudioInstructorRepository(), new FakeHallRepository(), new AllVisibleHiddenActors())
            .HandleAsync(new GetAvailableSlotsQuery(Tenant, From, To), _ => Task.FromResult(0), CancellationToken.None);

        Assert.Equal(new HashSet<TenantId> { other }, listed);
        Assert.Empty(forThisStudio);
    }
}
