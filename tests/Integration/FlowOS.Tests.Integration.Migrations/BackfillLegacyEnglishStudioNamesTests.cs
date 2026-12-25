// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #4881 — BuildStudioName wrote "{0}'s Studio" (the English template) for every tenant provisioned
// before #4734 fixed the default to "Студія «{0}»", and the name is persisted once at provisioning
// with no later render pass to correct it. This asserts the backfill migration against rows that
// already exist with the legacy template — a fresh database has nothing to backfill, so a smoke test
// alone would pass either way.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class BackfillLegacyEnglishStudioNamesTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeBackfillMigration = "20260901140414_AddSubscriptionAcceptedTerms";
    private const string BackfillMigration = "20260901223910_BackfillLegacyEnglishStudioNames";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_studio_name_backfill_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task TheBackfillMigration_RewritesEveryLegacyEnglishName_AsTheUkrainianTemplate_AndLeavesOthersAlone()
    {
        var legacySimple = new TenantId(Guid.NewGuid());
        var legacyMultiWord = new TenantId(Guid.NewGuid());
        var alreadyCorrect = new TenantId(Guid.NewGuid());
        var unrelatedName = new TenantId(Guid.NewGuid());

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeBackfillMigration);

        // The fixture rows are inserted with RAW SQL, naming only the columns that exist at
        // BeforeBackfillMigration — deliberately, and not through ctx.Tenants.Add. EF writes every column
        // the CURRENT Tenant model maps, while the schema here is three months older, so the two drift
        // apart the moment anyone adds a column to the aggregate: #5447's tenants.about broke this test
        // with `42703: column "about" of relation "tenants" does not exist`, on a change that has nothing
        // to do with studio names, and every future column would have done the same. A migration test's
        // fixture has to speak the schema version it is testing.
        await using (var ctx = new PlatformDbContext(Options()))
        {
            await InsertLegacyTenantAsync(ctx, legacySimple, "Симба's Studio", "legacy-simple");
            await InsertLegacyTenantAsync(ctx, legacyMultiWord, "Синтез Йога's Studio", "legacy-multi-word");
            await InsertLegacyTenantAsync(ctx, alreadyCorrect, "Студія «Вже Виправлена»", "already-correct");
            await InsertLegacyTenantAsync(ctx, unrelatedName, "Йога Студіо Хрещатик", "unrelated");
        }

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BackfillMigration);

        await using var read = new PlatformDbContext(Options());

        Assert.Equal("Студія «Симба»", await NameOfAsync(read, legacySimple));
        Assert.Equal("Студія «Синтез Йога»", await NameOfAsync(read, legacyMultiWord));

        // Not touched: already carries the Ukrainian template, and never carried the legacy suffix.
        Assert.Equal("Студія «Вже Виправлена»", await NameOfAsync(read, alreadyCorrect));
        Assert.Equal("Йога Студіо Хрещатик", await NameOfAsync(read, unrelatedName));
    }

    // id, name and status are the only columns this schema version requires without a default; slug
    // defaults to '' and is set here because the test's rows must be distinguishable. status 1 = Active.
    private static Task InsertLegacyTenantAsync(PlatformDbContext ctx, TenantId id, string name, string slug) =>
        ctx.Database.ExecuteSqlRawAsync(
            """insert into platform.tenants (id, name, slug, status) values ({0}, {1}, {2}, 1)""",
            id.Value, name, slug);

    // Raw for the same reason the insert above is: an EF read materializes a Tenant, so it SELECTs every
    // column the current model maps — `select t.about …` against a schema that has no such column yet.
    // The assertion is about one column, so it reads one column.
    private static async Task<string> NameOfAsync(PlatformDbContext ctx, TenantId id) =>
        await ctx.Database.SqlQueryRaw<string>(
            """select name as "Value" from platform.tenants where id = {0}""", id.Value).SingleAsync();
}
