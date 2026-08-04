using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.ContentHub;

// Parity guard for PlatformContentPageRepository — it already carries .Include(p => p.Blocks)
// correctly (see ContentPageBlocksIncludeTests for the sibling that did not). Proves the two
// repositories stay in sync so a future edit to one cannot silently drop the Include on the other.
[Trait("Category", "RequiresContainer")]
public sealed class PlatformContentPageBlocksIncludeTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_contenthub_platform_blocks_include_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<ContentHubPlatformDbContext> Options() =>
        new DbContextOptionsBuilder<ContentHubPlatformDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

    private static PlatformContentPage NewPageWithBlocks(PlatformActorId actorId, Slug slug)
    {
        var page = PlatformContentPage.Create(actorId, slug, "Засновниця", DateTimeOffset.UtcNow);
        page.UpdateContent(
            "Засновниця",
            [ContentBlock.CreateRichText(0, new RichTextPayload("Привіт"))],
            SeoMetadata.Empty,
            DateTimeOffset.UtcNow);
        return page;
    }

    [Fact]
    public async Task FindAsync_OnAFreshDbContext_LoadsTheBlocks()
    {
        await using (var ctx = new ContentHubPlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = PlatformActorId.New();
        var slug = Slug.Create("zasnovnicya");
        ContentPageId pageId;

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var repo = new PlatformContentPageRepository(ctx);
            var page = NewPageWithBlocks(actorId, slug);
            await repo.AddAsync(page, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
            pageId = page.Id;
        }

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var repo = new PlatformContentPageRepository(ctx);
            var loaded = await repo.FindAsync(actorId, pageId, CancellationToken.None);

            Assert.NotNull(loaded);
            Assert.Single(loaded!.Blocks);
        }
    }

    [Fact]
    public async Task FindBySlugAsync_OnAFreshDbContext_LoadsTheBlocks()
    {
        await using (var ctx = new ContentHubPlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = PlatformActorId.New();
        var slug = Slug.Create("prostir");

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var repo = new PlatformContentPageRepository(ctx);
            await repo.AddAsync(NewPageWithBlocks(actorId, slug), CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var repo = new PlatformContentPageRepository(ctx);
            var loaded = await repo.FindBySlugAsync(actorId, slug, CancellationToken.None);

            Assert.NotNull(loaded);
            Assert.Single(loaded!.Blocks);
        }
    }
}
