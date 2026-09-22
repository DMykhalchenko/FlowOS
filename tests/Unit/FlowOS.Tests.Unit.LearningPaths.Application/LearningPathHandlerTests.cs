using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Application;

public class LearningPathHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static LearningPath PathWithStep(TenantId tenantId, string slug = "intro")
    {
        var path = LearningPath.Create(tenantId, slug, "Intro", DateTimeOffset.UtcNow);
        path.AddStep("Step 1", null, null, true, DateTimeOffset.UtcNow);
        return path;
    }

    // ─── CreateLearningPathHandler ───────────────────────────────────────────

    [Fact]
    public async Task CreateLearningPath_SlugNotTaken_CreatesAndReturnsDto()
    {
        var repo = new FakeLearningPathRepository();
        var handler = new CreateLearningPathHandler(repo);

        var dto = await handler.HandleAsync(
            new CreateLearningPathCommand(Tenant, "intro-yoga", "Intro to Yoga"),
            CancellationToken.None);

        Assert.Equal("intro-yoga", dto.Slug);
        Assert.Equal("Draft", dto.Status);
        Assert.Single(repo.All);
    }

    [Fact]
    public async Task CreateLearningPath_SlugTaken_Throws()
    {
        var repo = new FakeLearningPathRepository();
        repo.Add(LearningPath.Create(Tenant, "intro-yoga", "Old", DateTimeOffset.UtcNow));

        var handler = new CreateLearningPathHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateLearningPathCommand(Tenant, "intro-yoga", "New"),
                CancellationToken.None));
        Assert.Equal("learning_path.slug_taken", ex.Message);
    }

    // ─── PublishLearningPathHandler ──────────────────────────────────────────

    [Fact]
    public async Task PublishLearningPath_WithStep_ReturnsPublishedDto()
    {
        var path = PathWithStep(Tenant);
        var repo = new FakeLearningPathRepository(path);
        var handler = new PublishLearningPathHandler(repo);

        var dto = await handler.HandleAsync(
            new PublishLearningPathCommand(Tenant, path.Id),
            CancellationToken.None);

        Assert.Equal("Published", dto.Status);
    }

    [Fact]
    public async Task PublishLearningPath_NotFound_Throws()
    {
        var repo = new FakeLearningPathRepository();
        var handler = new PublishLearningPathHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new PublishLearningPathCommand(Tenant, LearningPathId.New()),
                CancellationToken.None));
        Assert.Equal("learning_path.not_found", ex.Message);
    }

    // ─── AddStepHandler ──────────────────────────────────────────────────────

    [Fact]
    public async Task AddStep_AppendsStepToPath()
    {
        var path = LearningPath.Create(Tenant, "path", "Path", DateTimeOffset.UtcNow);
        var repo = new FakeLearningPathRepository(path);
        var handler = new AddStepHandler(repo);

        var dto = await handler.HandleAsync(
            new AddStepCommand(Tenant, path.Id, "Step 1", null, null, true),
            CancellationToken.None);

        Assert.Single(dto.Steps);
    }

    // ─── Tenant isolation ────────────────────────────────────────────────────

    [Fact]
    public async Task FindAsync_DifferentTenant_ReturnsNull()
    {
        var owner = TenantId.New();
        var other = TenantId.New();
        var path = LearningPath.Create(owner, "slug", "Title", DateTimeOffset.UtcNow);
        var repo = new FakeLearningPathRepository(path);

        var result = await repo.FindAsync(path.Id, other, CancellationToken.None);

        Assert.Null(result);
    }

    // ─── GetLearningPathQueryHandler ─────────────────────────────────────────

    [Fact]
    public async Task GetLearningPath_Found_ReturnsDetailWithSteps()
    {
        var path = PathWithStep(Tenant);
        var repo = new FakeLearningPathRepository(path);
        var handler = new GetLearningPathQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetLearningPathQuery(Tenant, path.Id), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(path.Id.Value, dto!.Id);
        Assert.Single(dto.Steps);
        Assert.Equal("Step 1", dto.Steps[0].Title);
    }

    [Fact]
    public async Task GetLearningPath_DifferentTenant_ReturnsNull()
    {
        var path = PathWithStep(Tenant);
        var repo = new FakeLearningPathRepository(path);
        var handler = new GetLearningPathQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetLearningPathQuery(TenantId.New(), path.Id), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetLearningPath_NotFound_ReturnsNull()
    {
        var repo = new FakeLearningPathRepository();
        var handler = new GetLearningPathQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetLearningPathQuery(Tenant, LearningPathId.New()), CancellationToken.None);

        Assert.Null(dto);
    }

    // ─── GetPublishedLearningPathQueryHandler ────────────────────────────────

    [Fact]
    public async Task GetPublishedLearningPath_PublishedPath_ReturnsDto()
    {
        var path = PathWithStep(Tenant, "intro");
        path.Publish(DateTimeOffset.UtcNow);
        var repo = new FakeLearningPathRepository(path);
        var handler = new GetPublishedLearningPathQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetPublishedLearningPathQuery(Tenant, "intro"),
            CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("intro", dto!.Slug);
        Assert.Single(dto.Steps);
    }

    [Fact]
    public async Task GetPublishedLearningPath_DraftPath_ReturnsNull()
    {
        var path = PathWithStep(Tenant, "draft-path");
        var repo = new FakeLearningPathRepository(path);
        var handler = new GetPublishedLearningPathQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetPublishedLearningPathQuery(Tenant, "draft-path"),
            CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetPublishedLearningPath_UnknownSlug_ReturnsNull()
    {
        var repo = new FakeLearningPathRepository();
        var handler = new GetPublishedLearningPathQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetPublishedLearningPathQuery(Tenant, "nonexistent"),
            CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetPublishedLearningPath_DifferentTenant_ReturnsNull()
    {
        var path = PathWithStep(Tenant, "path");
        path.Publish(DateTimeOffset.UtcNow);
        var repo = new FakeLearningPathRepository(path);
        var handler = new GetPublishedLearningPathQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetPublishedLearningPathQuery(TenantId.New(), "path"),
            CancellationToken.None);

        Assert.Null(dto);
    }
}

// ─── Test doubles ────────────────────────────────────────────────────────────

internal sealed class FakeLearningPathRepository : ILearningPathRepository
{
    private readonly List<LearningPath> _store = [];

    public IReadOnlyList<LearningPath> All => _store;

    public FakeLearningPathRepository(params LearningPath[] seed)
        => _store.AddRange(seed);

    public void Add(LearningPath path) => _store.Add(path);

    public Task<LearningPath?> FindAsync(LearningPathId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));

    public Task<LearningPath?> FindBySlugAsync(TenantId tenantId, string slug, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.Slug == slug));

    public Task<bool> SlugExistsAsync(TenantId tenantId, string slug, CancellationToken cancellationToken)
        => Task.FromResult(_store.Any(p => p.TenantId == tenantId && p.Slug == slug));

    public Task<(IReadOnlyList<LearningPath> Items, int Total)> GetPagedAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        var q = _store.Where(p => p.TenantId == tenantId);
        if (statusFilter.HasValue)
            q = q.Where(p => p.Status == statusFilter.Value);
        var list = q.ToList();
        return Task.FromResult<(IReadOnlyList<LearningPath>, int)>((list, list.Count));
    }

    public Task AddAsync(LearningPath path, CancellationToken cancellationToken)
    {
        _store.Add(path);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
