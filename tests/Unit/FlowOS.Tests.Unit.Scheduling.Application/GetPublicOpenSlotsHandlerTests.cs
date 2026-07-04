using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #1987 — the Discover feed focuses the teacher, so the public-slots query must surface the
// instructor's linked PlatformActorId (used by the Web layer to resolve the teacher's aura + avatar).
public sealed class GetPublicOpenSlotsHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Later = Now.AddHours(1);

    [Fact]
    public async Task ProjectsInstructorActorId_FromLinkedInstructor()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Tenant, "Олена");
        instructor.LinkActor(actorId);

        var slot = ScheduleSlot.Create(Tenant, "Ранкова Хатха", new TimeRange(Now, Later), 10, instructor.Id);
        slot.OpenBooking();

        var result = await Handle(instructors: [instructor], slots: [slot]);

        var dto = Assert.Single(result);
        Assert.Equal("Олена", dto.InstructorDisplayName);
        Assert.Equal(actorId.Value, dto.InstructorActorId);
    }

    [Fact]
    public async Task InstructorActorId_IsNull_WhenInstructorNotLinked()
    {
        var instructor = StudioInstructor.Create(Tenant, "Staff");
        var slot = ScheduleSlot.Create(Tenant, "Open Mat", new TimeRange(Now, Later), 10, instructor.Id);
        slot.OpenBooking();

        var result = await Handle(instructors: [instructor], slots: [slot]);

        Assert.Null(Assert.Single(result).InstructorActorId);
    }

    private static async Task<IReadOnlyList<PublicSlotDto>> Handle(
        IReadOnlyList<StudioInstructor> instructors, IReadOnlyList<ScheduleSlot> slots)
    {
        var instructorRepo = new FakeStudioInstructorRepository();
        foreach (var i in instructors)
            await instructorRepo.AddAsync(i, CancellationToken.None);

        var slotRepo = new FakeScheduleSlotRepository();
        foreach (var s in slots)
            await slotRepo.AddAsync(s, CancellationToken.None);

        var handler = new GetPublicOpenSlotsHandler(slotRepo, instructorRepo);
        return await handler.HandleAsync(new GetPublicOpenSlotsQuery(Now.AddMinutes(-5), Later.AddHours(1)), CancellationToken.None);
    }
}
