using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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
[Collection(ContentHubPostgresCollection.Name)]
public sealed class ContentPageBlocksIncludeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"ch_blocks_include_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<ContentHubDbContext> Options() =>
        new DbContextOptionsBuilder<ContentHubDbContext>()
            .UseNpgsql(_connectionString)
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

    // #13881 — the stored rows come back sorted by a random id, so the last block of the page can be the first in memory. The
    // empty block at the end is given an id below the text's, which is the state the live prices page was found in.
    [Fact]
    public async Task FindBySlugAsync_WhenTheRowsComeBackOutOfOrder_StillDescribesThePageByItsFirstText()
    {
        await using (var ctx = new ContentHubDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenantId = TenantId.New();
        var slug = Slug.Create("tsiny");
        var text = ContentBlock.CreateRichText(1, new RichTextPayload("Пробне заняття — 300 грн."));
        var empty = ContentBlock.CreateRichText(2, new RichTextPayload(""));
        while (string.CompareOrdinal(empty.Id.Value.ToString("N"), text.Id.Value.ToString("N")) > 0)
            empty = ContentBlock.CreateRichText(2, new RichTextPayload(""));

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);
            await repo.AddAsync(
                ContentPage.Create(tenantId, slug, "Ціни", [ContentBlock.CreateHeading(0, new HeadingPayload("Ціни", 2)), text, empty], DateTimeOffset.UnixEpoch),
                CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var loaded = await new ContentPageRepository(ctx).FindBySlugAsync(tenantId, slug, CancellationToken.None);

            Assert.Equal(empty.Id, loaded!.Blocks.First(b => b.BlockType == BlockType.RichText).Id);
            Assert.Equal("Пробне заняття — 300 грн.", loaded.EffectiveSeo.Description);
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

    // D52-X36 — the list of a space's pages reads the first line of each page's text, so the one query that serves it must bring the
    // blocks along (a plain list query does not). It is also Published-only, newest first, and bounded.
    [Fact]
    public async Task GetPublishedWithBlocksAsync_OnAFreshDbContext_LoadsTheBlocks_PublishedOnly_NewestFirst_AndBounded()
    {
        await using (var ctx = new ContentHubDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenantId = TenantId.New();
        var older = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);

            var oldPage = ContentPage.Create(tenantId, Slug.Create("starsha"), "Старша",
                [ContentBlock.CreateRichText(0, new RichTextPayload("Перший абзац старшої.\n\nДругий.")), ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"))], older);
            oldPage.Publish(older);

            var newPage = ContentPage.Create(tenantId, Slug.Create("novisha"), "Новіша",
                [ContentBlock.CreateRichText(0, new RichTextPayload("**Новіша** сторінка.")), ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"))], older.AddDays(1));
            newPage.Publish(older.AddDays(1));

            var draft = ContentPage.Create(tenantId, Slug.Create("chernetka"), "Чернетка",
                [ContentBlock.CreateRichText(0, new RichTextPayload("Не для публіки."))], older.AddDays(2));

            foreach (var page in new[] { oldPage, newPage, draft }) await repo.AddAsync(page, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);

            var all = await repo.GetPublishedWithBlocksAsync(tenantId, 10, CancellationToken.None);
            Assert.Equal(["Новіша", "Старша"], all.Select(p => p.Title));
            Assert.Equal(["Новіша сторінка.", "Перший абзац старшої."], all.Select(p => p.ListExcerpt));

            var one = await repo.GetPublishedWithBlocksAsync(tenantId, 1, CancellationToken.None);
            Assert.Equal("Новіша", Assert.Single(one).Title);

            Assert.Empty(await repo.GetPublishedWithBlocksAsync(TenantId.New(), 10, CancellationToken.None));
        }
    }
}
