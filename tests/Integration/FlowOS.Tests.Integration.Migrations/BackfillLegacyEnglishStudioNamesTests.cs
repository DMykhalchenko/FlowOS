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

    public async Task InitializeAsync()
    {
        var databaseName = $"flowos_studio_name_backfill_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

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

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.Add(Tenant.Create(legacySimple, "Симба's Studio", "legacy-simple"));
            ctx.Tenants.Add(Tenant.Create(legacyMultiWord, "Синтез Йога's Studio", "legacy-multi-word"));
            ctx.Tenants.Add(Tenant.Create(alreadyCorrect, "Студія «Вже Виправлена»", "already-correct"));
            ctx.Tenants.Add(Tenant.Create(unrelatedName, "Йога Студіо Хрещатик", "unrelated"));
            await ctx.SaveChangesAsync();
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

    private static async Task<string> NameOfAsync(PlatformDbContext ctx, TenantId id) =>
        (await ctx.Tenants.AsNoTracking().FirstAsync(t => t.Id == id)).Name;
}
