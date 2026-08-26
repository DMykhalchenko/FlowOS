using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class ClaimSlotHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private const string DefaultTitle = "Morning Flow";
    private const string PractitionerName = "Olena Kovalenko";
    private static readonly FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId Space =
        FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId.New();

    private static ScheduleSlot OpenSlot()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        slot.OpenBooking();
        return slot;
    }

    [Fact]
    public async Task Claim_NoLinkedInstructorYet_CreatesLinksAndClaims()
    {
        var slots = new FakeScheduleSlotRepository();
        var instructors = new FakeStudioInstructorRepository();
        var slot = OpenSlot();
        await slots.AddAsync(slot, CancellationToken.None);

        var actorId = new PlatformActorId(Guid.NewGuid());
        var handler = new ClaimSlotHandler(slots, instructors, new FakePractitionerAvailabilityRepository());

        var dto = await handler.HandleAsync(
            new ClaimSlotCommand(Tenant, slot.Id, actorId, PractitionerName), CancellationToken.None);

        Assert.Equal("BookingOpen", dto.Status);

        var linked = await instructors.GetByLinkedActorIdsAsync([actorId], CancellationToken.None);
        var instructor = Assert.Single(linked);
        Assert.Equal(Tenant, instructor.TenantId);
        Assert.Equal(PractitionerName, instructor.DisplayName);
        Assert.Equal(instructor.Id, slot.InstructorId);
    }

    [Fact]
    public async Task Claim_ExistingLinkedInstructorAtTenant_ReusesIt_DoesNotCreateAnother()
    {
        var slots = new FakeScheduleSlotRepository();
        var instructors = new FakeStudioInstructorRepository();
        var slot = OpenSlot();
        await slots.AddAsync(slot, CancellationToken.None);

        var actorId = new PlatformActorId(Guid.NewGuid());
        var existing = StudioInstructor.Create(Tenant, PractitionerName);
        existing.LinkActor(actorId);
        await instructors.AddAsync(existing, CancellationToken.None);

        var handler = new ClaimSlotHandler(slots, instructors, new FakePractitionerAvailabilityRepository());
        await handler.HandleAsync(new ClaimSlotCommand(Tenant, slot.Id, actorId, PractitionerName), CancellationToken.None);

        var linked = await instructors.GetByLinkedActorIdsAsync([actorId], CancellationToken.None);
        var instructor = Assert.Single(linked);
        Assert.Equal(existing.Id, instructor.Id);
        Assert.Equal(existing.Id, slot.InstructorId);
    }

    [Fact]
    public async Task Claim_SlotAlreadyClaimed_Throws()
    {
        var slots = new FakeScheduleSlotRepository();
        var instructors = new FakeStudioInstructorRepository();
        var slot = OpenSlot();
        slot.AssignInstructor(FlowOS.Modules.Scheduling.Domain.ValueObjects.StudioInstructorId.New());
        await slots.AddAsync(slot, CancellationToken.None);

        var actorId = new PlatformActorId(Guid.NewGuid());
        var handler = new ClaimSlotHandler(slots, instructors, new FakePractitionerAvailabilityRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ClaimSlotCommand(Tenant, slot.Id, actorId, PractitionerName), CancellationToken.None));

        Assert.Equal("schedule.slot_already_claimed", ex.Message);
    }

    [Fact]
    public async Task Claim_PractitionerUnavailableForRange_Throws_AndDoesNotClaim()
    {
        var slots = new FakeScheduleSlotRepository();
        var instructors = new FakeStudioInstructorRepository();
        var availability = new FakePractitionerAvailabilityRepository();
        var slot = OpenSlot();
        await slots.AddAsync(slot, CancellationToken.None);

        var actorId = new PlatformActorId(Guid.NewGuid());
        var unavailable = PractitionerAvailability.Create(actorId);
        unavailable.ReplaceRangesInWindow(
            Now.AddHours(-1), Later.AddHours(1),
            [new FlowOS.Modules.Scheduling.Domain.ValueObjects.TimeRange(Now, Later)],
            Now);
        availability.Add(unavailable);

        var handler = new ClaimSlotHandler(slots, instructors, availability);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ClaimSlotCommand(Tenant, slot.Id, actorId, PractitionerName), CancellationToken.None));

        Assert.Equal("schedule.practitioner_calendar_unavailable", ex.Message);
        Assert.Null(slot.InstructorId);
        var linked = await instructors.GetByLinkedActorIdsAsync([actorId], CancellationToken.None);
        Assert.Empty(linked);
    }

    [Fact]
    public async Task Claim_SlotNotFound_Throws()
    {
        var slots = new FakeScheduleSlotRepository();
        var instructors = new FakeStudioInstructorRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var handler = new ClaimSlotHandler(slots, instructors, new FakePractitionerAvailabilityRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new ClaimSlotCommand(Tenant, FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId.New(), actorId, PractitionerName),
                CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
    }
}

public sealed class GetUnclaimedOpenSlotsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private const string DefaultTitle = "Morning Flow";
    private static readonly FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId Space =
        FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId.New();

    [Fact]
    public async Task ReturnsOnlyBookingOpenSlotsWithNoInstructorAssigned()
    {
        var repo = new FakeScheduleSlotRepository();

        var unclaimed = ScheduleSlot.CreateHistoricalFixture(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        unclaimed.OpenBooking();
        await repo.AddAsync(unclaimed, CancellationToken.None);

        var claimed = ScheduleSlot.CreateHistoricalFixture(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        claimed.OpenBooking();
        claimed.AssignInstructor(FlowOS.Modules.Scheduling.Domain.ValueObjects.StudioInstructorId.New());
        await repo.AddAsync(claimed, CancellationToken.None);

        var draft = ScheduleSlot.CreateHistoricalFixture(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        await repo.AddAsync(draft, CancellationToken.None);

        var handler = new GetUnclaimedOpenSlotsHandler(repo);
        var result = await handler.HandleAsync(
            new GetUnclaimedOpenSlotsQuery(Tenant, Now.AddDays(-1), Now.AddDays(1)), CancellationToken.None);

        var dto = Assert.Single(result);
        Assert.Equal(unclaimed.Id.Value, dto.Id);
    }
}
