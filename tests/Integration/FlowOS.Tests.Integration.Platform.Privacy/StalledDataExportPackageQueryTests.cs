// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #4668, against a REAL database: Status and BuiltAtUtc are plain columns, but the whole point is that
/// they translate to real SQL against real rows rather than an in-memory approximation of the same
/// filter.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class StalledDataExportPackageQueryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Token = "export-token-for-tests-only";

    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"platform_privacy_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PlatformDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(_interceptor)
            .Options;

    private PlatformDbContext Db() => new(Options());

    private DataExportPackage BuiltPackage(DateTimeOffset builtAt)
    {
        var package = DataExportPackage.Begin(
            new PlatformActorId(Guid.NewGuid()), new PrivacyRequestId(Guid.NewGuid()), builtAt);
        package.Build("privacy-exports/stall-test/package.zip", DataExportDeliveryLink.Issue(Token, builtAt), builtAt);
        package.ClearDomainEvents();
        return package;
    }

    [Fact]
    public async Task FindsABuiltPackageWithNoVerdictPastTheTimeout()
    {
        var now = DateTimeOffset.UtcNow;
        var package = BuiltPackage(now - DataExportDeliveryStallTimeout.Value - TimeSpan.FromMinutes(1));

        await using (var db = Db())
        {
            db.DataExportPackages.Add(package);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var stalled = await new DataExportPackageRepository(read)
            .GetStalledBuiltAsync(now - DataExportDeliveryStallTimeout.Value, 200, default);

        var found = Assert.Single(stalled);
        Assert.Equal(package.Id, found.Id);
    }

    [Fact]
    public async Task NeverReturnsAPackageStillWithinTheTimeout()
    {
        var now = DateTimeOffset.UtcNow;
        var package = BuiltPackage(now.AddMinutes(-1));

        await using (var db = Db())
        {
            db.DataExportPackages.Add(package);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var stalled = await new DataExportPackageRepository(read)
            .GetStalledBuiltAsync(now - DataExportDeliveryStallTimeout.Value, 200, default);

        Assert.Empty(stalled);
    }

    [Fact]
    public async Task NeverReturnsADeliveredPackage_EvenOneBuiltLongAgo()
    {
        var now = DateTimeOffset.UtcNow;
        var builtAt = now - DataExportDeliveryStallTimeout.Value - TimeSpan.FromDays(1);
        var package = BuiltPackage(builtAt);
        package.RecordDelivered(builtAt.AddSeconds(5));

        await using (var db = Db())
        {
            db.DataExportPackages.Add(package);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var stalled = await new DataExportPackageRepository(read)
            .GetStalledBuiltAsync(now - DataExportDeliveryStallTimeout.Value, 200, default);

        Assert.Empty(stalled);
    }
}
