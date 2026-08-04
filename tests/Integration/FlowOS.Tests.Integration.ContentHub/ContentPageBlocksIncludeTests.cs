using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.ContentHub;

// #3520 — ContentPageRepository.FindAsync/FindBySlugAsync silently returned an empty Blocks
// collection on any FRESH DbContext, because the query had no .Include(p => p.Blocks). Every
// existing test ran against FakeContentPageRepository (an in-memory Application-layer double that
// always hands back the full in-process object graph), so the missing Include was invisible to the
// whole suite — this class of bug is EF navigation loading, and it only exists against a real
// DbContext/provider. A live check against Postgres found and fixed it; nothing here re-fixes the
// repository, this is the regression guard so it cannot silently return on a future edit.
[Trait("Category", "RequiresContainer")]
public sealed class ContentPageBlocksIncludeTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_contenthub_blocks_include_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<ContentHubDbContext> Options() =>
        new DbContextOptionsBuilder<ContentHubDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

    private static ContentPage NewPageWithBlocks(TenantId tenantId, Slug slug) =>
        ContentPage.Create(
            tenantId, slug, "Про студію",
            [ContentBlock.CreateRichText(0, new RichTextPayload("Ласкаво просимо"))],
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task FindAsync_OnAFreshDbContext_LoadsTheBlocks()
    {
        await using (var ctx = new ContentHubDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenantId = TenantId.New();
        var slug = Slug.Create("pro-studiyu");
        ContentPageId pageId;

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);
            var page = NewPageWithBlocks(tenantId, slug);
            await repo.AddAsync(page, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
            pageId = page.Id;
        }

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);
            var loaded = await repo.FindAsync(tenantId, pageId, CancellationToken.None);

            Assert.NotNull(loaded);
            Assert.Single(loaded!.Blocks);
        }
    }

    [Fact]
    public async Task FindBySlugAsync_OnAFreshDbContext_LoadsTheBlocks()
    {
        await using (var ctx = new ContentHubDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenantId = TenantId.New();
        var slug = Slug.Create("pro-prostir");

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);
            await repo.AddAsync(NewPageWithBlocks(tenantId, slug), CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);
            var loaded = await repo.FindBySlugAsync(tenantId, slug, CancellationToken.None);

            Assert.NotNull(loaded);
            Assert.Single(loaded!.Blocks);
        }
    }
}
