// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

public class PublicPlansTests
{
    private static readonly PlanOwner Teacher = PlanOwner.Practitioner(new PlatformActorId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static LearningPath Published(PlanOwner owner, string slug, DateTimeOffset at, PathFormSpec? form = null, EnrollmentSubject? audience = null)
    {
        var path = LearningPath.Create(owner, slug, slug, at, form, audience);
        path.AddStep("Step 1", null, null, isRequired: true, at);
        path.Publish(at);
        return path;
    }

    private static Task<IReadOnlyList<PublicPlanDto>> ReadAsync(FakeLearningPathRepository paths, FakeEnrollmentRepository enrollments) =>
        new GetPublicPlansQueryHandler(paths, enrollments).HandleAsync(new GetPublicPlansQuery(Teacher), CancellationToken.None);

    [Fact]
    public async Task ListsOnlyPublishedPlansAnyoneMayStart_InTheOrderTheyWerePublished()
    {
        var later = Published(Teacher, "later", Now.AddDays(1));
        var first = Published(Teacher, "first", Now);
        var draft = LearningPath.Create(Teacher, "draft", "draft", Now);
        var personal = Published(Teacher, "personal", Now, audience: EnrollmentSubject.OfActor(new PlatformActorId(Guid.NewGuid())));
        var foreign = Published(PlanOwner.Practitioner(new PlatformActorId(Guid.NewGuid())), "foreign", Now);

        var plans = await ReadAsync(new FakeLearningPathRepository(later, first, draft, personal, foreign), new FakeEnrollmentRepository());

        Assert.Equal(["first", "later"], plans.Select(p => p.Slug));
    }

    [Fact]
    public async Task APlan_SaysHowEachStepCloses_AndHowManyStudentsItHas()
    {
        var plan = LearningPath.Create(Teacher, "basics", "Basics", Now, PathFormSpec.Levelled(["A", "B", "C"]));
        var series = Guid.NewGuid();
        plan.AddStep("Breath", null, null, isRequired: true, Now);
        plan.AddStep("First class", null, null, isRequired: true, Now, disciplineKey: "vinyasa");
        plan.AddStep("Sun", null, null, isRequired: true, Now, disciplineKey: "vinyasa", seriesId: series);
        plan.SetDisciplines("vinyasa", null, Now);
        plan.Publish(Now);
        var enrollments = new FakeEnrollmentRepository(
            Enrollment.Enrol(plan, EnrollmentSubject.OfActor(new PlatformActorId(Guid.NewGuid())), Now),
            Enrollment.Enrol(plan, EnrollmentSubject.OfActor(new PlatformActorId(Guid.NewGuid())), Now));

        var dto = Assert.Single(await ReadAsync(new FakeLearningPathRepository(plan), enrollments));

        Assert.Equal((PathForm.Levels, "vinyasa", 3, 2), (dto.Form, dto.DisciplineKey, dto.LevelCount, dto.StudentCount));
        Assert.Equal([(null, null), ("vinyasa", null), ("vinyasa", (Guid?)series)], dto.Steps.Select(s => (s.DisciplineKey, s.SeriesId)));
    }

    [Fact]
    public async Task NoPlan_ReadsAsAnEmptyList() =>
        Assert.Empty(await ReadAsync(new FakeLearningPathRepository(), new FakeEnrollmentRepository()));
}
