using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.ContentHub;

// Parity guard for PlatformContentPageRepository — it already carries .Include(p => p.Blocks)
// correctly (see ContentPageBlocksIncludeTests for the sibling that did not). Proves the two
// repositories stay in sync so a future edit to one cannot silently drop the Include on the other.
[Trait("Category", "RequiresContainer")]
[Collection(ContentHubPostgresCollection.Name)]
public sealed class PlatformContentPageBlocksIncludeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"ch_platform_blocks_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<ContentHubPlatformDbContext> Options() =>
        new DbContextOptionsBuilder<ContentHubPlatformDbContext>()
            .UseNpgsql(_connectionString)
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

    // D52-X36 — the twin of the tenant test: the actor's pages with their blocks, Published only, newest first, bounded.
    [Fact]
    public async Task GetPublishedWithBlocksAsync_OnAFreshDbContext_LoadsTheBlocks_PublishedOnly_NewestFirst_AndBounded()
    {
        await using (var ctx = new ContentHubPlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = PlatformActorId.New();
        var older = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var repo = new PlatformContentPageRepository(ctx);

            var oldPage = PlatformContentPage.Create(actorId, Slug.Create("starsha"), "Старша", older);
            oldPage.UpdateContent("Старша", [ContentBlock.CreateRichText(0, new RichTextPayload("Перший абзац старшої.\n\nДругий.")), ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"))], SeoMetadata.Empty, older);
            oldPage.Publish(older);

            var newPage = PlatformContentPage.Create(actorId, Slug.Create("novisha"), "Новіша", older.AddDays(1));
            newPage.UpdateContent("Новіша", [ContentBlock.CreateRichText(0, new RichTextPayload("**Новіша** сторінка.")), ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"))], SeoMetadata.Empty, older.AddDays(1));
            newPage.Publish(older.AddDays(1));

            var draft = PlatformContentPage.Create(actorId, Slug.Create("chernetka"), "Чернетка", older.AddDays(2));
            draft.UpdateContent("Чернетка", [ContentBlock.CreateRichText(0, new RichTextPayload("Не для публіки."))], SeoMetadata.Empty, older.AddDays(2));

            foreach (var page in new[] { oldPage, newPage, draft }) await repo.AddAsync(page, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new ContentHubPlatformDbContext(Options()))
        {
            var repo = new PlatformContentPageRepository(ctx);

            var all = await repo.GetPublishedWithBlocksAsync(actorId, 10, CancellationToken.None);
            Assert.Equal(["Новіша", "Старша"], all.Select(p => p.Title));
            Assert.Equal(["Новіша сторінка.", "Перший абзац старшої."], all.Select(p => p.ListExcerpt));

            var one = await repo.GetPublishedWithBlocksAsync(actorId, 1, CancellationToken.None);
            Assert.Equal("Новіша", Assert.Single(one).Title);

            Assert.Empty(await repo.GetPublishedWithBlocksAsync(PlatformActorId.New(), 10, CancellationToken.None));
        }
    }
}
