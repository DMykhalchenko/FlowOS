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

    // #2500 — the student's disciplines are a HARD filter on discovery (page-canon §6c A). Until this,
    // the query took no discipline at all and did not project one, so the onboarding gate forced a
    // choice that changed nothing about what the student saw.
    [Fact]
    public async Task Disciplines_HardFilterTheResult_NotRankIt()
    {
        var yoga = OpenSlot("Ранкова Хатха", discipline: "yoga");
        var capoeira = OpenSlot("Roda", discipline: "capoeira");

        var result = await Handle(instructors: [], slots: [yoga, capoeira], disciplines: ["yoga"]);

        Assert.Equal("Ранкова Хатха", Assert.Single(result).Title);
    }

    // A slot carrying no discipline matches no chosen discipline, so a hard filter drops it. The
    // alternative — treating "no discipline" as "matches everything" — would make an un-disciplined
    // slot quietly universal, which is the same silence the discipline was introduced to end.
    [Fact]
    public async Task ASlotWithNoDiscipline_DoesNotSurvive_AHardFilter()
    {
        var result = await Handle(
            instructors: [],
            slots: [OpenSlot("Open Mat", discipline: null)],
            disciplines: ["yoga"]);

        Assert.Empty(result);
    }

    // The followed cells («Обране», studios, tracked actors) reuse this handler and pass no discipline —
    // an explicit subscription must not be filtered by the system on the human's behalf.
    [Fact]
    public async Task NoDisciplines_LeavesTheResultUnfiltered()
    {
        var result = await Handle(
            instructors: [],
            slots: [OpenSlot("Roda", discipline: "capoeira"), OpenSlot("Open Mat", discipline: null)],
            disciplines: null);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task DisciplineMatching_IsCaseInsensitive()
    {
        var result = await Handle(
            instructors: [],
            slots: [OpenSlot("Ранкова Хатха", discipline: "Yoga")],
            disciplines: ["yoga"]);

        Assert.Single(result);
    }

    private static ScheduleSlot OpenSlot(string title, string? discipline)
    {
        var slot = ScheduleSlot.Create(Tenant, title, new TimeRange(Now, Later), 10, discipline: discipline);
        slot.OpenBooking();
        return slot;
    }

    private static async Task<IReadOnlyList<PublicSlotDto>> Handle(
        IReadOnlyList<StudioInstructor> instructors,
        IReadOnlyList<ScheduleSlot> slots,
        IReadOnlyList<string>? disciplines = null)
    {
        var instructorRepo = new FakeStudioInstructorRepository();
        foreach (var i in instructors)
            await instructorRepo.AddAsync(i, CancellationToken.None);

        var slotRepo = new FakeScheduleSlotRepository();
        foreach (var s in slots)
            await slotRepo.AddAsync(s, CancellationToken.None);

        var handler = new GetPublicOpenSlotsHandler(slotRepo, instructorRepo);
        return await handler.HandleAsync(
            new GetPublicOpenSlotsQuery(Now.AddMinutes(-5), Later.AddHours(1), disciplines),
            CancellationToken.None);
    }
}
