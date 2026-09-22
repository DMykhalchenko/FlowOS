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
        var path = LearningPath.Create(Tenant, "path", "Path", Now);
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
            new EnrolStudentCommand(Tenant, path.Id, Client),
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
        var path = LearningPath.Create(Tenant, "path", "Path", Now);
        path.AddStep("Step", null, null, true, Now);
        var pathRepo = new FakeLearningPathRepository(path);
        var handler = new EnrolStudentHandler(pathRepo, new FakeEnrollmentRepository(), new FakePointsPort());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new EnrolStudentCommand(Tenant, path.Id, Client), CancellationToken.None));
        Assert.Equal("enrollment.path_not_published", ex.Message);
    }

    [Fact]
    public async Task EnrolStudent_AlreadyEnrolled_Throws()
    {
        var path = PublishedPath();
        var pathRepo = new FakeLearningPathRepository(path);
        var enrollRepo = new FakeEnrollmentRepository();
        var handler = new EnrolStudentHandler(pathRepo, enrollRepo, new FakePointsPort());

        await handler.HandleAsync(new EnrolStudentCommand(Tenant, path.Id, Client), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new EnrolStudentCommand(Tenant, path.Id, Client), CancellationToken.None));
        Assert.Equal("enrollment.already_enrolled", ex.Message);
    }

    // ─── MarkStepCompleteHandler ─────────────────────────────────────────────

    [Fact]
    public async Task MarkStepComplete_ValidStep_AwardsStepPoints()
    {
        var path = PublishedPath();
        var enrollment = Enrollment.Enrol(Tenant, path.Id, Client, path.Steps, Now);
        var enrollRepo = new FakeEnrollmentRepository(enrollment);
        var points = new FakePointsPort();
        var handler = new MarkStepCompleteHandler(enrollRepo, points);
        var stepId = path.Steps[0].Id;

        var dto = await handler.HandleAsync(
            new MarkStepCompleteCommand(Tenant, enrollment.Id, stepId),
            CancellationToken.None);

        Assert.Equal(1, dto.Progress.Count(p => p.IsComplete));
        Assert.Equal(1, points.TotalAwarded);
        Assert.Equal(5, points.TotalPoints);
    }

    [Fact]
    public async Task MarkStepComplete_LastRequiredStep_AwardsStepAndPathPoints()
    {
        var path = LearningPath.Create(Tenant, "p", "P", Now);
        path.AddStep("Only Step", null, null, isRequired: true, Now);
        path.Publish(Now);
        var enrollment = Enrollment.Enrol(Tenant, path.Id, Client, path.Steps, Now);
        var enrollRepo = new FakeEnrollmentRepository(enrollment);
        var points = new FakePointsPort();
        var handler = new MarkStepCompleteHandler(enrollRepo, points);

        await handler.HandleAsync(
            new MarkStepCompleteCommand(Tenant, enrollment.Id, path.Steps[0].Id),
            CancellationToken.None);

        Assert.Equal(2, points.TotalAwarded);
        Assert.Equal(55, points.TotalPoints);
    }

    // ─── WithdrawEnrollmentHandler ───────────────────────────────────────────

    [Fact]
    public async Task WithdrawEnrollment_Active_ReturnsWithdrawnView()
    {
        var path = PublishedPath();
        var enrollment = Enrollment.Enrol(Tenant, path.Id, Client, path.Steps, Now);
        var enrollRepo = new FakeEnrollmentRepository(enrollment);
        var handler = new WithdrawEnrollmentHandler(enrollRepo);

        var dto = await handler.HandleAsync(
            new WithdrawEnrollmentCommand(Tenant, enrollment.Id),
            CancellationToken.None);

        Assert.Equal("Withdrawn", dto.Status);
    }

    // ─── GetStudentEnrollmentsHandler ────────────────────────────────────────

    [Fact]
    public async Task GetStudentEnrollments_ReturnsOnlyMatchingTenantAndClient()
    {
        var path = PublishedPath();
        var e1 = Enrollment.Enrol(Tenant, path.Id, Client, path.Steps, Now);
        var otherTenant = TenantId.New();
        var e2 = Enrollment.Enrol(otherTenant, path.Id, Client, path.Steps, Now);
        var enrollRepo = new FakeEnrollmentRepository(e1, e2);
        var handler = new GetStudentEnrollmentsQueryHandler(enrollRepo);

        var result = await handler.HandleAsync(
            new GetStudentEnrollmentsQuery(Tenant, Client),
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
                new GetEnrollmentProgressQuery(Tenant, EnrollmentId.New()),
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

        var mine = await enrolHandler.HandleAsync(new EnrolStudentCommand(Tenant, path.Id, Client), CancellationToken.None);
        await enrolHandler.HandleAsync(new EnrolStudentCommand(Tenant, path.Id, otherClient), CancellationToken.None);
        // A different path's enrollment must not leak into this path's review — the whole point of the
        // "everyone enrolled in ONE path" read (LearningPathDetail spec), not GetByClientAsync's own axis.
        await otherEnrolHandler.HandleAsync(new EnrolStudentCommand(Tenant, otherPath.Id, Client), CancellationToken.None);

        var markHandler = new MarkStepCompleteHandler(enrollRepo, points);
        await markHandler.HandleAsync(
            new MarkStepCompleteCommand(Tenant, new EnrollmentId(mine.EnrollmentId), path.Steps[0].Id), CancellationToken.None);

        var handler = new GetEnrollmentsForLearningPathQueryHandler(enrollRepo);
        var result = await handler.HandleAsync(
            new GetEnrollmentsForLearningPathQuery(Tenant, path.Id), CancellationToken.None);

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
            new GetEnrollmentsForLearningPathQuery(Tenant, path.Id), CancellationToken.None);

        Assert.Empty(result);
    }
}

// ─── Test doubles ────────────────────────────────────────────────────────────

internal sealed class FakeEnrollmentRepository : IEnrollmentRepository
{
    private readonly List<Enrollment> _store = [];

    public IReadOnlyList<Enrollment> All => _store;

    public FakeEnrollmentRepository(params Enrollment[] seed) => _store.AddRange(seed);

    public Task<Enrollment?> FindAsync(EnrollmentId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(e => e.Id == id && e.TenantId == tenantId));

    public Task<Enrollment?> FindActiveAsync(TenantId tenantId, LearningPathId learningPathId, Guid clientId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(e =>
            e.TenantId == tenantId
            && e.LearningPathId == learningPathId
            && e.ClientId == clientId
            && e.Status == EnrollmentStatus.Active));

    public async Task<IReadOnlyList<Enrollment>> GetByClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => await Task.FromResult(_store.Where(e => e.TenantId == tenantId && e.ClientId == clientId).ToList());

    public async Task<IReadOnlyList<Enrollment>> GetByLearningPathAsync(TenantId tenantId, LearningPathId learningPathId, CancellationToken cancellationToken)
        => await Task.FromResult(_store.Where(e => e.TenantId == tenantId && e.LearningPathId == learningPathId).ToList());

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

    public Task AwardAsync(TenantId tenantId, Guid clientId, int points, string reason, CancellationToken cancellationToken)
    {
        TotalAwarded++;
        TotalPoints += points;
        return Task.CompletedTask;
    }
}
