using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

// D52-X77 — a personal plan is for one student; D52-J1 — a plan names its discipline.
public class PersonalPlanHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlanOwner Teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
    private static readonly EnrollmentSubject Student = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));
    private static readonly EnrollmentSubject Stranger = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));

    private static LearningPath Personal(EnrollmentSubject? audience = null)
    {
        var path = LearningPath.Create(Teacher, "for-her", "For her", Now, audience: audience ?? Student);
        path.AddStep("Step", null, null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public async Task Create_WithAnAudience_MakesAPersonalPlan()
    {
        var repo = new FakeLearningPathRepository();

        await new CreateLearningPathHandler(repo).HandleAsync(new CreateLearningPathCommand(Teacher, "for-her", "For her", Audience: Student), CancellationToken.None);

        var plan = Assert.Single(repo.All);
        Assert.True(plan.IsPersonal);
        Assert.Equal(Student, plan.Audience);
    }

    // Review of #12533: the disciplines are part of the one create, so a refusal leaves no plan behind.
    [Fact]
    public async Task Create_WithDisciplines_SavesThemInTheSameCommit()
    {
        var repo = new FakeLearningPathRepository();

        await new CreateLearningPathHandler(repo).HandleAsync(new CreateLearningPathCommand(Teacher, "both", "Both", DisciplineKey: "yoga", SecondDisciplineKey: "pilates"), CancellationToken.None);

        var plan = Assert.Single(repo.All);
        Assert.Equal("yoga", plan.DisciplineKey);
        Assert.Equal("pilates", plan.SecondDisciplineKey);
    }

    [Fact]
    public async Task Create_WithTheSameDisciplineTwice_IsRefusedAndSavesNothing()
    {
        var repo = new FakeLearningPathRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateLearningPathHandler(repo).HandleAsync(
            new CreateLearningPathCommand(Teacher, "dup", "Dup", DisciplineKey: "yoga", SecondDisciplineKey: "yoga"), CancellationToken.None));

        Assert.Equal("learning_path.disciplines_must_differ", ex.Message);
        Assert.Empty(repo.All);
    }

    [Fact]
    public void Create_WithoutAnAudience_IsNotPersonal()
        => Assert.False(LearningPath.Create(Teacher, "open", "Open", Now).IsPersonal);

    [Fact]
    public void Create_AClientAudienceOnATeacherPlan_IsRefused()
        => Assert.Equal("learning_path.audience_invalid", Refusal(() => LearningPath.Create(Teacher, "x", "X", Now, audience: EnrollmentSubject.OfClient(Guid.NewGuid()))));

    [Fact]
    public void Create_ATeacherAsTheirOwnAudience_IsRefused()
        => Assert.Equal("enrollment.cannot_enrol_in_own_plan", Refusal(() => LearningPath.Create(Teacher, "x", "X", Now, audience: new EnrollmentSubject(EnrollmentSubjectKind.PlatformActor, Teacher.Id))));

    [Fact]
    public void Create_AnEmptyAudienceId_IsRefused()
        => Assert.Equal("learning_path.audience_invalid", Refusal(() => LearningPath.Create(Teacher, "x", "X", Now, audience: new EnrollmentSubject(EnrollmentSubjectKind.PlatformActor, Guid.Empty))));

    [Fact]
    public void Enrol_TheStudentOfAPersonalPlan_Works()
        => Assert.Equal(Student.Id, Enrollment.Enrol(Personal(), Student, Now).SubjectId);

    [Fact]
    public void Enrol_SomeoneElseInAPersonalPlan_IsRefused()
        => Assert.Equal("enrollment.not_your_plan", Refusal(() => Enrollment.Enrol(Personal(), Stranger, Now)));

    [Fact]
    public async Task APersonalPlan_ReadsAsAbsent_ToEveryoneButItsStudent()
    {
        var repo = new FakeLearningPathRepository(Personal());
        var read = new GetPublishedLearningPathQueryHandler(repo);

        Assert.Null(await read.HandleAsync(new GetPublishedLearningPathQuery(Teacher, "for-her"), CancellationToken.None));
        Assert.Null(await read.HandleAsync(new GetPublishedLearningPathQuery(Teacher, "for-her", Stranger), CancellationToken.None));
        Assert.NotNull(await read.HandleAsync(new GetPublishedLearningPathQuery(Teacher, "for-her", Student), CancellationToken.None));
    }

    [Fact]
    public async Task SetPlanDisciplines_SavesBoth_AndAnotherOwnerSeesNotFound()
    {
        var plan = Personal();
        var repo = new FakeLearningPathRepository(plan);
        var handler = new SetPlanDisciplinesHandler(repo);

        var dto = await handler.HandleAsync(new SetPlanDisciplinesCommand(Teacher, plan.Id, "yoga", "pilates"), CancellationToken.None);

        Assert.Equal("yoga", plan.DisciplineKey);
        Assert.Equal("pilates", plan.SecondDisciplineKey);
        Assert.Equal(plan.Id.Value, dto.Id);

        var intruder = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(new SetPlanDisciplinesCommand(intruder, plan.Id, "x", null), CancellationToken.None));
        Assert.Equal("learning_path.not_found", ex.Message);
    }
}
