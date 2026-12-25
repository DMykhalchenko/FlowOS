// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class DataExportPackageEmptinessProbeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_data_export_package_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() =>
        new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWithAnExportPackage()
    {
        var actorId = PlatformActorId.New();
        var package = DataExportPackage.Begin(actorId, PrivacyRequestId.New(), DateTimeOffset.UtcNow);

        await using (var db = Db())
        {
            db.DataExportPackages.Add(package);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new DataExportPackageEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoExportPackage()
    {
        await using var read = Db();
        var answer = await new DataExportPackageEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
