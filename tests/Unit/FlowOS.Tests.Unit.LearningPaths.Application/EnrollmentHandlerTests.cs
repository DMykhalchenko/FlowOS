using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Ports;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

public class EnrollmentHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static LearningPath PublishedPath()
    {
        var path = LearningPath.Create(PlanOwner.Studio(Tenant), "path", "Path", Now);
        path.AddStep("Step 1", null, null, isRequired: true, Now);
        path.AddStep("Step 2", null, null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    // ─── EnrolStudentHandler ─────────────────────────────────────────────────

    [Fact]
    public async Task EnrolStudent_PublishedPath_CreatesEnrollmentAndAwardsPoints()
    {
        var path = PublishedPath();
        var pathRepo = new FakeLearningPathRepository(path);
        var enrollRepo = new FakeEnrollmentRepository();
        var points = new FakePointsPort();
        var handler = new EnrolStudentHandler(pathRepo, enrollRepo, points);

        var dto = await handler.HandleAsync(
            new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)),
            CancellationToken.None);

        Assert.Equal("Active", dto.Status);
        Assert.Equal(2, dto.TotalSteps);
        Assert.Single(enrollRepo.All);
        Assert.Equal(1, points.TotalAwarded);
        Assert.Equal(10, points.TotalPoints);
    }

    [Fact]
    public async Task EnrolStudent_PathNotPublished_Throws()
    {
        var path = LearningPath.Create(PlanOwner.Studio(Tenant), "path", "Path", Now);
        path.AddStep("Step", null, null, true, Now);
        var pathRepo = new FakeLearningPathRepository(path);
        var handler = new EnrolStudentHandler(pathRepo, new FakeEnrollmentRepository(), new FakePointsPort());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None));
        Assert.Equal("enrollment.path_not_published", ex.Message);
    }

    [Fact]
    public async Task EnrolStudent_AlreadyEnrolled_Throws()
    {
        var path = PublishedPath();
        var pathRepo = new FakeLearningPathRepository(path);
        var enrollRepo = new FakeEnrollmentRepository();
        var handler = new EnrolStudentHandler(pathRepo, enrollRepo, new FakePointsPort());

        await handler.HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None));
        Assert.Equal("enrollment.already_enrolled", ex.Message);
    }

    [Fact]
    public async Task EnrolStudent_AlreadyEnrolled_InAPathSinceUnpublished_ReportsNotPublished()
    {
        // The Published check precedes the duplicate check — the order this handler had before DEC-146.
        var path = PublishedPath();
        var enrollRepo = new FakeEnrollmentRepository();
        var handler = new EnrolStudentHandler(new FakeLearningPathRepository(path), enrollRepo, new FakePointsPort());
        await handler.HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None);
        path.Unpublish(Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None));
        Assert.Equal("enrollment.path_not_published", ex.Message);
    }

    // ─── MarkStepCompleteHandler ─────────────────────────────────────────────

    [Fact]
    public async Task MarkStepComplete_ValidStep_AwardsStepPoints()
    {
        var path = PublishedPath();
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Client), Now);
        var enrollRepo = new FakeEnrollmentRepository(enrollment);
        var points = new FakePointsPort();
        var handler = new MarkStepCompleteHandler(enrollRepo, points);
        var stepId = path.Steps[0].Id;

        var dto = await handler.HandleAsync(
            new MarkStepCompleteCommand(PlanOwner.Studio(Tenant), enrollment.Id, stepId),
            CancellationToken.None);

        Assert.Equal(1, dto.Progress.Count(p => p.IsComplete));
        Assert.Equal(1, points.TotalAwarded);
        Assert.Equal(5, points.TotalPoints);
    }

    [Fact]
    public async Task MarkStepComplete_LastRequiredStep_AwardsStepAndPathPoints()
    {
        var path = LearningPath.Create(PlanOwner.Studio(Tenant), "p", "P", Now);
        path.AddStep("Only Step", null, null, isRequired: true, Now);
        path.Publish(Now);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Client), Now);
        var enrollRepo = new FakeEnrollmentRepository(enrollment);
        var points = new FakePointsPort();
        var handler = new MarkStepCompleteHandler(enrollRepo, points);

        await handler.HandleAsync(
            new MarkStepCompleteCommand(PlanOwner.Studio(Tenant), enrollment.Id, path.Steps[0].Id),
            CancellationToken.None);

        Assert.Equal(2, points.TotalAwarded);
        Assert.Equal(55, points.TotalPoints);
    }

    // #5246 — regression for the bug this task's own live-click verification found:
    // GamificationPointsAdapter passed the literal "learning_paths" as Gamification's idempotency
    // SOURCE for every award, so a second student completing a step under the same tenant collided
    // with the first student's row and was silently dropped (Gamification enforces a (TenantId, Source)
    // UNIQUE constraint — PointTransaction.cs's own doc comment). Asserted on the CORRELATION KEY each
    // call actually carries, not merely on a count, because TotalAwarded alone cannot distinguish "two
    // real awards" from "two calls that would collide under a real unique constraint" — the fake has no
    // constraint to violate, which is exactly why the original bug reached a live click undetected.
    [Fact]
    public async Task MarkStepComplete_TwoDifferentEnrollments_UseDistinctCorrelationKeys()
    {
        var path = PublishedPath();
        var otherClient = Guid.NewGuid();
        var mine = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Client), Now);
        var theirs = Enrollment.Enrol(path, EnrollmentSubject.OfClient(otherClient), Now);
        var enrollRepo = new FakeEnrollmentRepository(mine, theirs);
        var points = new FakePointsPort();
        var handler = new MarkStepCompleteHandler(enrollRepo, points);

        await handler.HandleAsync(new MarkStepCompleteCommand(PlanOwner.Studio(Tenant), mine.Id, path.Steps[0].Id), CancellationToken.None);
        await handler.HandleAsync(new MarkStepCompleteCommand(PlanOwner.Studio(Tenant), theirs.Id, path.Steps[0].Id), CancellationToken.None);

        Assert.Equal(2, points.TotalAwarded);
        Assert.Equal(2, points.CorrelationKeys.Distinct().Count());
    }

    // ─── WithdrawEnrollmentHandler ───────────────────────────────────────────

    [Fact]
    public async Task WithdrawEnrollment_Active_ReturnsWithdrawnView()
    {
        var path = PublishedPath();
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Client), Now);
        var enrollRepo = new FakeEnrollmentRepository(enrollment);
        var handler = new WithdrawEnrollmentHandler(enrollRepo);

        var dto = await handler.HandleAsync(
            new WithdrawEnrollmentCommand(PlanOwner.Studio(Tenant), enrollment.Id),
            CancellationToken.None);

        Assert.Equal("Withdrawn", dto.Status);
    }

    // ─── GetStudentEnrollmentsHandler ────────────────────────────────────────

    [Fact]
    public async Task GetStudentEnrollments_ReturnsOnlyMatchingTenantAndClient()
    {
        var path = PublishedPath();
        var e1 = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Client), Now);
        var otherTenantPath = LearningPath.Create(PlanOwner.Studio(TenantId.New()), "path", "Path", Now);
        otherTenantPath.AddStep("Step", null, null, isRequired: true, Now);
        otherTenantPath.Publish(Now);
        var e2 = Enrollment.Enrol(otherTenantPath, EnrollmentSubject.OfClient(Client), Now);
        var enrollRepo = new FakeEnrollmentRepository(e1, e2);
        var handler = new GetStudentEnrollmentsQueryHandler(enrollRepo);

        var result = await handler.HandleAsync(
            new GetStudentEnrollmentsQuery(PlanOwner.Studio(Tenant), EnrollmentSubject.OfClient(Client)),
            CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(e1.Id.Value, result[0].EnrollmentId);
    }

    // ─── GetEnrollmentProgressHandler ───────────────────────────────────────

    [Fact]
    public async Task GetEnrollmentProgress_NotFound_Throws()
    {
        var enrollRepo = new FakeEnrollmentRepository();
        var handler = new GetEnrollmentProgressQueryHandler(enrollRepo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new GetEnrollmentProgressQuery(PlanOwner.Studio(Tenant), EnrollmentId.New()),
                CancellationToken.None));
        Assert.Equal("enrollment.not_found", ex.Message);
    }

    // ─── GetEnrollmentsForLearningPathQueryHandler (#5243 — LearningPathDetail's progress section) ────

    [Fact]
    public async Task GetEnrollmentsForLearningPath_ReturnsEveryEnrollment_ScopedToThatPathAndTenant()
    {
        var path = PublishedPath();
        var otherPath = PublishedPath();
        var otherClient = Guid.NewGuid();
        var enrollRepo = new FakeEnrollmentRepository();
        var points = new FakePointsPort();
        var enrolHandler = new EnrolStudentHandler(new FakeLearningPathRepository(path), enrollRepo, points);
        var otherEnrolHandler = new EnrolStudentHandler(new FakeLearningPathRepository(otherPath), enrollRepo, points);

        var mine = await enrolHandler.HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None);
        await enrolHandler.HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(otherClient)), CancellationToken.None);
        // A different path's enrollment must not leak into this path's review — the whole point of the
        // "everyone enrolled in ONE path" read (LearningPathDetail spec), not GetBySubjectAsync's own axis.
        await otherEnrolHandler.HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), otherPath.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None);

        var markHandler = new MarkStepCompleteHandler(enrollRepo, points);
        await markHandler.HandleAsync(
            new MarkStepCompleteCommand(PlanOwner.Studio(Tenant), new EnrollmentId(mine.EnrollmentId), path.Steps[0].Id), CancellationToken.None);

        var handler = new GetEnrollmentsForLearningPathQueryHandler(enrollRepo);
        var result = await handler.HandleAsync(
            new GetEnrollmentsForLearningPathQuery(PlanOwner.Studio(Tenant), path.Id), CancellationToken.None);

        Assert.Equal(2, result.Count);
        var mineView = Assert.Single(result, v => v.EnrollmentId == mine.EnrollmentId);
        Assert.Equal(Client, mineView.ClientId);
        // Both steps AddStep'd by PublishedPath() are required=true, so the required fraction equals the
        // plain step count here — the distinction matters once an optional step exists (untested here,
        // it is the domain's own IsRequired flag that GetEnrollmentsForLearningPathQueryHandler passes
        // through unfiltered, leaving the required-filter to the Web client composition, #5243).
        Assert.Equal(2, mineView.Progress.Count);
        Assert.Equal(1, mineView.Progress.Count(p => p.IsComplete));
    }

    [Fact]
    public async Task GetEnrollmentsForLearningPath_NoEnrollments_ReturnsEmpty()
    {
        var path = PublishedPath();
        var handler = new GetEnrollmentsForLearningPathQueryHandler(new FakeEnrollmentRepository());

        var result = await handler.HandleAsync(
            new GetEnrollmentsForLearningPathQuery(PlanOwner.Studio(Tenant), path.Id), CancellationToken.None);

        Assert.Empty(result);
    }

    // ─── GetEnrollmentsForSubjectsQueryHandler (#5246/#6306 — «Навчання» cell's cross-tenant source) ──

    [Fact]
    public async Task GetEnrollmentsForSubjects_ReturnsEnrollmentsFromEveryTenantTheClientSubjectsSpan()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var pathA = LearningPath.Create(PlanOwner.Studio(tenantA), "path-a", "Path A", Now);
        pathA.AddStep("Step", null, null, isRequired: true, Now);
        pathA.Publish(Now);
        var pathB = LearningPath.Create(PlanOwner.Studio(tenantB), "path-b", "Path B", Now);
        pathB.AddStep("Step", null, null, isRequired: true, Now);
        pathB.Publish(Now);

        var clientInA = Guid.NewGuid();
        var clientInB = Guid.NewGuid();
        var unrelatedClient = Guid.NewGuid();

        var enrollRepo = new FakeEnrollmentRepository();
        var points = new FakePointsPort();
        await new EnrolStudentHandler(new FakeLearningPathRepository(pathA), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(tenantA), pathA.Id, EnrollmentSubject.OfClient(clientInA)), CancellationToken.None);
        await new EnrolStudentHandler(new FakeLearningPathRepository(pathB), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(tenantB), pathB.Id, EnrollmentSubject.OfClient(clientInB)), CancellationToken.None);
        // A third tenant's enrollment for a client id NOT in the query's set must not leak in — the
        // guard the cross-tenant read exists to be, mirroring CRM's own GetByLinkedActorAcrossTenantsAsync.
        var pathC = LearningPath.Create(PlanOwner.Studio(TenantId.New()), "path-c", "Path C", Now);
        pathC.AddStep("Step", null, null, isRequired: true, Now);
        pathC.Publish(Now);
        await new EnrolStudentHandler(new FakeLearningPathRepository(pathC), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(pathC.Owner, pathC.Id, EnrollmentSubject.OfClient(unrelatedClient)), CancellationToken.None);

        var handler = new GetEnrollmentsForSubjectsQueryHandler(enrollRepo);
        var result = await handler.HandleAsync(
            new GetEnrollmentsForSubjectsQuery([EnrollmentSubject.OfClient(clientInA), EnrollmentSubject.OfClient(clientInB)]),
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, v => v.TenantId == tenantA.Value && v.Subject.AsClientId() == clientInA);
        Assert.Contains(result, v => v.TenantId == tenantB.Value && v.Subject.AsClientId() == clientInB);
        Assert.DoesNotContain(result, v => v.Subject.Kind == EnrollmentSubjectKind.Client && v.Subject.AsClientId() == unrelatedClient);
    }

    [Fact]
    public async Task GetEnrollmentsAcrossTenants_RequiredFraction_ExcludesOptionalSteps()
    {
        // Mirrors LearningPathEnrollmentView's own filter (#5243) — MarkStepComplete's gate, not the raw
        // step count, so this read and the domain's own "is this done" question never disagree. Distinct
        // from GetEnrollmentsForLearningPathQueryHandler's own test above, which deliberately leaves the
        // filter unapplied and pushes it to the Web client instead — this handler applies it itself.
        var path = LearningPath.Create(PlanOwner.Studio(Tenant), "path", "Path", Now);
        path.AddStep("Required", null, null, isRequired: true, Now);
        path.AddStep("Optional", null, null, isRequired: false, Now);
        path.Publish(Now);

        var enrollRepo = new FakeEnrollmentRepository();
        var points = new FakePointsPort();
        var enrolled = await new EnrolStudentHandler(new FakeLearningPathRepository(path), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None);

        // Complete only the OPTIONAL step — the required fraction must stay 0/1, not 1/2.
        var optionalStepId = path.Steps.Single(s => !s.IsRequired).Id;
        await new MarkStepCompleteHandler(enrollRepo, points).HandleAsync(
            new MarkStepCompleteCommand(PlanOwner.Studio(Tenant), new EnrollmentId(enrolled.EnrollmentId), optionalStepId), CancellationToken.None);

        var handler = new GetEnrollmentsForSubjectsQueryHandler(enrollRepo);
        var result = await handler.HandleAsync(
            new GetEnrollmentsForSubjectsQuery([EnrollmentSubject.OfClient(Client)]), CancellationToken.None);

        var view = Assert.Single(result);
        Assert.Equal(1, view.RequiredTotal);
        Assert.Equal(0, view.RequiredComplete);
    }

    // ─── DEC-146 — plan ownership ────────────────────────────────────────────

    [Fact]
    public async Task EnrolStudent_TeacherPlan_EnrolsTheActor_AndAwardsNoPoints()
    {
        // Rule 5: points stay on studio plans — Gamification is tenant-scoped and a teacher plan has no tenant.
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var path = LearningPath.Create(teacher, "mine", "Mine", Now);
        path.AddStep("Lesson", Guid.NewGuid(), null, isRequired: true, Now);
        path.Publish(Now);
        var enrollRepo = new FakeEnrollmentRepository();
        var points = new FakePointsPort();
        var student = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));

        var enrolled = await new EnrolStudentHandler(new FakeLearningPathRepository(path), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(teacher, path.Id, student), CancellationToken.None);
        await new MarkStepCompleteHandler(enrollRepo, points).HandleAsync(
            new MarkStepCompleteCommand(teacher, new EnrollmentId(enrolled.EnrollmentId), path.Steps[0].Id), CancellationToken.None);

        Assert.Equal("Completed", Assert.Single(enrollRepo.All).Status.ToString());
        Assert.Equal(0, points.TotalAwarded);
    }

    [Fact]
    public async Task EnrolStudent_PlanOfAnotherOwner_ReadsAsNotPublished()
    {
        var path = PublishedPath();
        var handler = new EnrolStudentHandler(new FakeLearningPathRepository(path), new FakeEnrollmentRepository(), new FakePointsPort());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new EnrolStudentCommand(PlanOwner.Studio(TenantId.New()), path.Id, EnrollmentSubject.OfClient(Client)),
            CancellationToken.None));
        Assert.Equal("enrollment.path_not_published", ex.Message);
    }

    [Fact]
    public async Task EnrolStudent_SameGuidAsClientAndAsActor_AreDifferentSubjects()
    {
        // ADR-0019's collision case in memory: one Guid, two kinds, two plans — neither enrolment blocks the other.
        var shared = Guid.NewGuid();
        var studioPath = PublishedPath();
        var teacher = PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid()));
        var teacherPath = LearningPath.Create(teacher, "mine", "Mine", Now);
        teacherPath.AddStep("Lesson", null, null, isRequired: true, Now);
        teacherPath.Publish(Now);
        var enrollRepo = new FakeEnrollmentRepository();
        var points = new FakePointsPort();

        await new EnrolStudentHandler(new FakeLearningPathRepository(studioPath), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), studioPath.Id, EnrollmentSubject.OfClient(shared)), CancellationToken.None);
        await new EnrolStudentHandler(new FakeLearningPathRepository(teacherPath), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(teacher, teacherPath.Id, EnrollmentSubject.OfActor(PlatformActorId.From(shared))), CancellationToken.None);

        var acrossTenants = await new GetEnrollmentsForSubjectsQueryHandler(enrollRepo)
            .HandleAsync(new GetEnrollmentsForSubjectsQuery([EnrollmentSubject.OfClient(shared)]), CancellationToken.None);

        Assert.Equal(2, enrollRepo.All.Count);
        Assert.Equal(studioPath.Id.Value, Assert.Single(acrossTenants).LearningPathId);
    }

    // ─── Enrollment error codes reach the UI as sentences, not raw codes (#5246, mirrors
    // LegalDocumentErrorCodeTests' own reasoning — Enrollment.cs throws string literals a Domain
    // project cannot reference DomainErrorCodes from, so a renamed literal would otherwise still throw,
    // still get caught, and reach the student as «Error: enrollment.not_active» with no test watching) ──

    [Fact]
    public async Task Withdraw_NotActive_ThrowsTheCodeTheUiLooksUp()
    {
        var path = PublishedPath();
        var enrollRepo = new FakeEnrollmentRepository();
        var points = new FakePointsPort();
        var enrolled = await new EnrolStudentHandler(new FakeLearningPathRepository(path), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None);
        var withdrawHandler = new WithdrawEnrollmentHandler(enrollRepo);
        await withdrawHandler.HandleAsync(new WithdrawEnrollmentCommand(PlanOwner.Studio(Tenant), new EnrollmentId(enrolled.EnrollmentId)), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => withdrawHandler.HandleAsync(
            new WithdrawEnrollmentCommand(PlanOwner.Studio(Tenant), new EnrollmentId(enrolled.EnrollmentId)), CancellationToken.None));

        Assert.Equal(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Enrollment.NotActive, ex.Message);
        Assert.True(FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.TryLocalize(ex.Message, out var message, "uk"));
        Assert.NotEmpty(message);
    }

    [Fact]
    public async Task MarkStepComplete_UnknownStep_ThrowsTheCodeTheUiLooksUp()
    {
        var path = PublishedPath();
        var enrollRepo = new FakeEnrollmentRepository();
        var points = new FakePointsPort();
        var enrolled = await new EnrolStudentHandler(new FakeLearningPathRepository(path), enrollRepo, points)
            .HandleAsync(new EnrolStudentCommand(PlanOwner.Studio(Tenant), path.Id, EnrollmentSubject.OfClient(Client)), CancellationToken.None);
        var markHandler = new MarkStepCompleteHandler(enrollRepo, points);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => markHandler.HandleAsync(
            new MarkStepCompleteCommand(PlanOwner.Studio(Tenant), new EnrollmentId(enrolled.EnrollmentId), new StepId(Guid.NewGuid())), CancellationToken.None));

        Assert.Equal(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Enrollment.StepNotInPath, ex.Message);
        Assert.True(FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.TryLocalize(ex.Message, out var message, "uk"));
        Assert.NotEmpty(message);
    }
}

// ─── Test doubles ────────────────────────────────────────────────────────────

internal sealed class FakeEnrollmentRepository : IEnrollmentRepository
{
    private readonly List<Enrollment> _store = [];

    public IReadOnlyList<Enrollment> All => _store;

    public FakeEnrollmentRepository(params Enrollment[] seed) => _store.AddRange(seed);

    public Task<Enrollment?> FindAsync(EnrollmentId id, PlanOwner owner, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(e => e.Id == id && e.PlanOwner == owner));

    public Task<Enrollment?> FindActiveAsync(LearningPathId learningPathId, EnrollmentSubject subject, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(e =>
            e.LearningPathId == learningPathId
            && e.Subject == subject
            && e.Status == EnrollmentStatus.Active));

    public async Task<IReadOnlyList<Enrollment>> GetBySubjectAsync(PlanOwner owner, EnrollmentSubject subject, CancellationToken cancellationToken)
        => await Task.FromResult(_store.Where(e => e.PlanOwner == owner && e.Subject == subject).ToList());

    public async Task<IReadOnlyList<Enrollment>> GetByLearningPathAsync(PlanOwner owner, LearningPathId learningPathId, CancellationToken cancellationToken)
        => await Task.FromResult(_store.Where(e => e.PlanOwner == owner && e.LearningPathId == learningPathId).ToList());

    public async Task<IReadOnlyList<Enrollment>> GetForSubjectsAsync(IReadOnlyCollection<EnrollmentSubject> subjects, CancellationToken cancellationToken)
        => await Task.FromResult(_store.Where(e => subjects.Contains(e.Subject)).ToList());

    public Task<IReadOnlyList<Enrollment>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Enrollment>>(_store.Where(e =>
            (e.PlanOwnerKind == PlanOwnerKind.Practitioner && e.PlanOwnerId == actorId.Value)
            || (e.SubjectKind == EnrollmentSubjectKind.PlatformActor && e.SubjectId == actorId.Value)).ToList());

    public Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken)
    {
        _store.Add(enrollment);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}

internal sealed class FakePointsPort : IPointsPort
{
    public int TotalAwarded { get; private set; }
    public int TotalPoints { get; private set; }
    public List<string> CorrelationKeys { get; } = [];

    public Task AwardAsync(TenantId tenantId, Guid clientId, int points, string correlationKey, string reason, CancellationToken cancellationToken)
    {
        TotalAwarded++;
        TotalPoints += points;
        CorrelationKeys.Add(correlationKey);
        return Task.CompletedTask;
    }
}
