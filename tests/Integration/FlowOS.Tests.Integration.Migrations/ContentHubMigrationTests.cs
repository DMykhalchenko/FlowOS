using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class ContentHubMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_contenthub_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<ContentHubDbContext> Options()
    {
        return new DbContextOptionsBuilder<ContentHubDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "content_hub"))
            .Options;
    }

    [Fact]
    public async Task ContentHub_MigratesCleanly()
    {
        await using var ctx = new ContentHubDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task LegacyBlobRow_IsConvertedToRichTextBlock_OnMigration()
    {
        // Step 1: apply only InitialSchema (the v1 migration that has body/body_format).
        var optionsV1 = new DbContextOptionsBuilder<ContentHubDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "content_hub"))
            .Options;

        await using (var ctx = new ContentHubDbContext(optionsV1))
        {
            await ctx.Database.MigrateAsync(targetMigration: "20260609040133_InitialSchema");

            // Seed a legacy row directly with SQL to bypass the domain model.
            await ctx.Database.ExecuteSqlRawAsync(@"
                INSERT INTO content_hub.content_pages
                    (id, tenant_id, slug, title, status, body, body_format, created_at, updated_at)
                VALUES
                    ('a1b2c3d4-0000-0000-0000-000000000001',
                     'f0000000-0000-0000-0000-000000000001',
                     'legacy-page', 'Legacy Page', 'Draft',
                     '# Hello from legacy', 'Markdown',
                     now(), now())
            ");
        }

        // Step 2: apply the rest of the migrations (including ReplaceContentBodyWithBlocks).
        await using (var ctx = new ContentHubDbContext(optionsV1))
        {
            await ctx.Database.MigrateAsync();
        }

        // Step 3: assert the content_blocks table has one RichText block for the seeded page.
        await using (var ctx = new ContentHubDbContext(optionsV1))
        {
            // Query via the typed shadow property + a captured value so EF parameterizes it. Comparing
            // EF.Property<Guid> against an inlined Guid literal makes EF generate a SQL literal through the
            // ContentPageId↔Guid converter, which throws InvalidCastException on EF 10 (the struct is not
            // IConvertible).
            var pageId = new ContentPageId(Guid.Parse("a1b2c3d4-0000-0000-0000-000000000001"));
            var blocks = await ctx.ContentBlocks
                .Where(b => EF.Property<ContentPageId>(b, "ContentPageId") == pageId)
                .ToListAsync();

            Assert.Single(blocks);
            Assert.Equal("RichText", blocks[0].BlockType.ToString());
            Assert.Equal(1, blocks[0].Order);
            Assert.NotNull(blocks[0].RichText);
            Assert.Equal("# Hello from legacy", blocks[0].RichText!.Value.Markdown);
        }
    }

    [Fact]
    public async Task EmptyBlobRow_ReceivesNoBlock_OnMigration()
    {
        // Its own fresh database, independent of the one InitializeAsync already prepared for this
        // instance — mirrors what the pre-shared-container `.Replace(...)` trick was doing, without
        // depending on the exact primary database's name string.
        var emptyDbName = $"flowos_contenthub_empty_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(emptyDbName);
        var cs = postgres.GetConnectionString(emptyDbName);
        var options = new DbContextOptionsBuilder<ContentHubDbContext>()
            .UseNpgsql(cs, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "content_hub"))
            .Options;

        await using (var ctx = new ContentHubDbContext(options))
        {
            await ctx.Database.MigrateAsync(targetMigration: "20260609040133_InitialSchema");

            await ctx.Database.ExecuteSqlRawAsync(@"
                INSERT INTO content_hub.content_pages
                    (id, tenant_id, slug, title, status, body, body_format, created_at, updated_at)
                VALUES
                    ('b1b2c3d4-0000-0000-0000-000000000002',
                     'f0000000-0000-0000-0000-000000000001',
                     'empty-page', 'Empty Page', 'Draft',
                     '', 'Markdown',
                     now(), now())
            ");
        }

        await using (var ctx = new ContentHubDbContext(options))
        {
            await ctx.Database.MigrateAsync();
        }

        await using (var ctx = new ContentHubDbContext(options))
        {
            var pageId = new ContentPageId(Guid.Parse("b1b2c3d4-0000-0000-0000-000000000002"));
            var blocks = await ctx.ContentBlocks
                .Where(b => EF.Property<ContentPageId>(b, "ContentPageId") == pageId)
                .ToListAsync();

            Assert.Empty(blocks);
        }
    }
}
