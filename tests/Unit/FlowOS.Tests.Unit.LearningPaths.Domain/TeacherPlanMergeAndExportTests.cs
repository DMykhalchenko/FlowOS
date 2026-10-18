using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Domain;

// #6305, DEC-146 (item 5 is DEC-154's) S2 — what a teacher-owned plan adds to the module's person references: it moves on an
// account merge (DEC-137) and it describes itself into the teacher's data export.
public class TeacherPlanMergeAndExportTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Retired = PlatformActorId.From(Guid.NewGuid());
    private static readonly PlatformActorId Survivor = PlatformActorId.From(Guid.NewGuid());

    private static LearningPath PublishedPlan(PlanOwner owner)
    {
        var path = LearningPath.Create(owner, "breath", "Breath daily", Now);
        path.AddStep("Full breath", null, null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    [Fact]
    public void MoveOwnerOnMerge_TeacherPlan_MovesToSurvivorWithTheGivenSlug()
    {
        var plan = PublishedPlan(PlanOwner.Practitioner(Retired));

        plan.MoveOwnerOnMerge(Retired, Survivor, "breath-1a2b3c4d", Now);

        Assert.Equal(PlanOwner.Practitioner(Survivor), plan.Owner);
        Assert.Null(plan.TenantId);
        Assert.Equal("breath-1a2b3c4d", plan.Slug);
        var moved = Assert.IsType<LearningPathOwnerMovedOnMerge>(plan.DomainEvents.Last());
        Assert.Equal(Survivor, moved.SurvivorActorId);
        Assert.Equal(Retired, moved.RetiredActorId);
    }

    [Fact]
    public void MoveOwnerOnMerge_StudioPlan_Throws()
    {
        // The studio owner's id is compared as a Guid, so give it the retired actor's own Guid: only the
        // KIND can refuse this, which is the ADR-0019 collision the rule exists for.
        var plan = PublishedPlan(PlanOwner.Studio(new TenantId(Retired.Value)));

        var ex = Assert.Throws<InvalidOperationException>(() => plan.MoveOwnerOnMerge(Retired, Survivor, "breath", Now));
        Assert.Equal("learning_path.owner_not_merged_actor", ex.Message);
    }

    [Fact]
    public void MoveOwnerOnMerge_AnotherTeachersPlan_Throws()
    {
        var plan = PublishedPlan(PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid())));

        var ex = Assert.Throws<InvalidOperationException>(() => plan.MoveOwnerOnMerge(Retired, Survivor, "breath", Now));
        Assert.Equal("learning_path.owner_not_merged_actor", ex.Message);
    }

    [Fact]
    public void Enrollment_MoveOnMerge_MovesTheOwnerSnapshotOfATeacherPlan()
    {
        var student = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));
        var enrollment = Enrollment.Enrol(PublishedPlan(PlanOwner.Practitioner(Retired)), student, Now);

        enrollment.MoveOnMerge(Retired, Survivor, Now);

        Assert.Equal(PlanOwner.Practitioner(Survivor), enrollment.PlanOwner);
        Assert.Equal(student, enrollment.Subject);
        Assert.IsType<EnrollmentMovedOnMerge>(enrollment.DomainEvents.Last());
    }

    [Fact]
    public void Enrollment_MoveOnMerge_MovesAnActorSubject()
    {
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var enrollment = Enrollment.Enrol(PublishedPlan(teacher), EnrollmentSubject.OfActor(Retired), Now);

        enrollment.MoveOnMerge(Retired, Survivor, Now);

        Assert.Equal(EnrollmentSubject.OfActor(Survivor), enrollment.Subject);
        Assert.Equal(teacher, enrollment.PlanOwner);
    }

    [Fact]
    public void Enrollment_MoveOnMerge_AClientSubjectWithTheActorsGuid_Throws()
    {
        var enrollment = Enrollment.Enrol(
            PublishedPlan(PlanOwner.Studio(TenantId.New())), EnrollmentSubject.OfClient(Retired.Value), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => enrollment.MoveOnMerge(Retired, Survivor, Now));
        Assert.Equal("enrollment.not_held_by_merged_actor", ex.Message);
    }

    // The two accounts were teacher and student of one plan; merged, they are one person, who cannot be
    // enrolled in their own plan. The owner snapshot still moves (else owner-scoped reads lose the row).
    [Fact]
    public void Enrollment_MoveOnMerge_ThatWouldEnrolTheSurvivorInTheirOwnPlan_MovesAndWithdraws()
    {
        var enrollment = Enrollment.Enrol(
            PublishedPlan(PlanOwner.Practitioner(Retired)), EnrollmentSubject.OfActor(Survivor), Now);

        enrollment.MoveOnMerge(Retired, Survivor, Now);

        Assert.Equal(PlanOwner.Practitioner(Survivor), enrollment.PlanOwner);
        Assert.Equal(EnrollmentStatus.Withdrawn, enrollment.Status);
    }

    [Fact]
    public void LearningPathCreated_TeacherPlan_IsInTheTeachersExport()
    {
        var plan = LearningPath.Create(PlanOwner.Practitioner(Retired), "breath", "Breath daily", Now);
        var recorder = new Recorder();

        Assert.IsType<LearningPathCreated>(plan.DomainEvents.Single()).Describe(recorder);

        var record = Assert.Single(recorder.Records);
        Assert.Equal(PersonalDataSubject.Actor(Retired), record.Subject);
        Assert.Equal("learning_paths.plan", record.Section);
        Assert.Equal("Breath daily", record.Fields["title"]);
        Assert.Equal("breath", record.Fields["slug"]);
    }

    [Fact]
    public void LearningPathCreated_StudioPlan_DescribesNobody()
    {
        var plan = LearningPath.Create(PlanOwner.Studio(TenantId.New()), "breath", "Breath daily", Now);
        var recorder = new Recorder();

        Assert.IsType<LearningPathCreated>(plan.DomainEvents.Single()).Describe(recorder);

        Assert.Empty(recorder.Records);
    }

    // #6306 — the enrollment-lifecycle events (StudentEnrolled/StepCompleted/EnrollmentCompleted/
    // EnrollmentWithdrawn) mirror LearningPathCreated's own rule, from the SUBJECT's side rather than
    // the owner's: only a PlatformActor subject (a teacher-plan enrolment) describes anything — a Client
    // subject is a studio's own client, and CRM already owns that person's export.

    [Fact]
    public void StudentEnrolled_ActorSubject_IsInTheStudentsExport()
    {
        var teacher = PlanOwner.Practitioner(Retired);
        var plan = PublishedPlan(teacher);
        var student = PlatformActorId.From(Guid.NewGuid());
        var enrollment = Enrollment.Enrol(plan, EnrollmentSubject.OfActor(student), Now);
        var recorder = new Recorder();

        Assert.IsType<StudentEnrolled>(enrollment.DomainEvents.Single()).Describe(recorder);

        var record = Assert.Single(recorder.Records);
        Assert.Equal(PersonalDataSubject.Actor(student), record.Subject);
        Assert.Equal("learning_paths.enrollment", record.Section);
        Assert.Equal(enrollment.Id.Value.ToString(), record.Fields["enrollment_id"]);
    }

    [Fact]
    public void StudentEnrolled_ClientSubject_DescribesNobody()
    {
        var plan = PublishedPlan(PlanOwner.Studio(TenantId.New()));
        var enrollment = Enrollment.Enrol(plan, EnrollmentSubject.OfClient(Guid.NewGuid()), Now);
        var recorder = new Recorder();

        Assert.IsType<StudentEnrolled>(enrollment.DomainEvents.Single()).Describe(recorder);

        Assert.Empty(recorder.Records);
    }

    [Fact]
    public void StepCompleted_And_EnrollmentCompleted_ActorSubject_AreInTheStudentsExport()
    {
        var teacher = PlanOwner.Practitioner(Retired);
        var plan = PublishedPlan(teacher);
        var student = PlatformActorId.From(Guid.NewGuid());
        var enrollment = Enrollment.Enrol(plan, EnrollmentSubject.OfActor(student), Now);
        enrollment.ClearDomainEvents();

        enrollment.MarkStepComplete(plan.Steps[0].Id, Now);

        var events = enrollment.DomainEvents.ToList();
        var stepCompleted = Assert.IsType<StepCompleted>(events[0]);
        var completed = Assert.IsType<EnrollmentCompleted>(events[1]);

        var stepRecorder = new Recorder();
        stepCompleted.Describe(stepRecorder);
        var stepRecord = Assert.Single(stepRecorder.Records);
        Assert.Equal(PersonalDataSubject.Actor(student), stepRecord.Subject);
        Assert.Equal("learning_paths.step_completed", stepRecord.Section);

        var completedRecorder = new Recorder();
        completed.Describe(completedRecorder);
        var completedRecord = Assert.Single(completedRecorder.Records);
        Assert.Equal(PersonalDataSubject.Actor(student), completedRecord.Subject);
        Assert.Equal("learning_paths.enrollment_completed", completedRecord.Section);
    }

    [Fact]
    public void EnrollmentWithdrawn_ActorSubject_IsInTheStudentsExport()
    {
        var teacher = PlanOwner.Practitioner(Retired);
        var plan = PublishedPlan(teacher);
        var student = PlatformActorId.From(Guid.NewGuid());
        var enrollment = Enrollment.Enrol(plan, EnrollmentSubject.OfActor(student), Now);
        enrollment.ClearDomainEvents();

        enrollment.Withdraw(Now);

        var withdrawn = Assert.IsType<EnrollmentWithdrawn>(enrollment.DomainEvents.Single());
        var recorder = new Recorder();
        withdrawn.Describe(recorder);

        var record = Assert.Single(recorder.Records);
        Assert.Equal(PersonalDataSubject.Actor(student), record.Subject);
        Assert.Equal("learning_paths.enrollment_withdrawn", record.Section);
    }

    private sealed class Recorder : IPersonalDataWriter
    {
        public List<Record> Records { get; } = [];

        public IPersonalDataRecord About(PersonalDataSubject subject, string section)
        {
            var record = new Record(subject, section);
            Records.Add(record);
            return record;
        }
    }

    private sealed class Record(PersonalDataSubject subject, string section) : IPersonalDataRecord
    {
        public PersonalDataSubject Subject { get; } = subject;
        public string Section { get; } = section;
        public Dictionary<string, string?> Fields { get; } = new(StringComparer.Ordinal);

        public IPersonalDataRecord Field(string name, string? value)
        {
            Fields[name] = value;
            return this;
        }

        public IPersonalDataRecord Field(string name, DateTimeOffset value) => Field(name, value.ToString("O"));
    }
}
