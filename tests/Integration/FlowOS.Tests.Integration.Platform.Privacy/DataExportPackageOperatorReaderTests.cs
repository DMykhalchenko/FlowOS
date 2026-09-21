// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>#5986, against a real database: the operator read must translate, and must not leak the credential.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class DataExportPackageOperatorReaderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Token = "operator-read-token-for-tests-only";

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

    private static DataExportPackage Package(DateTimeOffset requestedAt) =>
        DataExportPackage.Begin(new PlatformActorId(Guid.NewGuid()), new PrivacyRequestId(Guid.NewGuid()), requestedAt);

    [Fact]
    public async Task ReturnsUndeliveredPackages_AndOnlyRecentlyDeliveredOnes()
    {
        var now = DateTimeOffset.UtcNow;
        var building = Package(now.AddDays(-40));

        var recent = Package(now.AddDays(-3));
        recent.Build("privacy-exports/a.zip", DataExportDeliveryLink.Issue(Token, now.AddDays(-3)), now.AddDays(-3));
        recent.RecordDelivered(now.AddDays(-3));

        var old = Package(now.AddDays(-60));
        old.Build("privacy-exports/b.zip", DataExportDeliveryLink.Issue(Token, now.AddDays(-60)), now.AddDays(-60));
        old.RecordDelivered(now.AddDays(-59));

        var failed = Package(now.AddDays(-2));
        failed.Fail("privacy.export_assembly_failed", now.AddDays(-2));

        await using (var db = Db())
        {
            db.DataExportPackages.AddRange(building, recent, old, failed);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var rows = await new DataExportPackageOperatorReader(read).GetAsync(now.AddDays(-30), 200, default);

        Assert.Equal(
            new HashSet<Guid> { building.Id.Value, recent.Id.Value, failed.Id.Value },
            rows.Select(r => r.PackageId).ToHashSet());
        var delivered = Assert.Single(rows, r => r.PackageId == recent.Id.Value);
        Assert.Equal(0, delivered.LinkUseCount);
        Assert.Equal(DataExportDeliveryLink.UseBudget, delivered.LinkMaxUses);
        Assert.Equal("privacy.export_assembly_failed", rows.Single(r => r.PackageId == failed.Id.Value).FailureReason);
    }

    [Fact]
    public async Task ReportsWhetherTheRequestIsStillOpen_AndNullEmailWhenTheAccountIsGone()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Package(now.AddDays(-1));
        package.Fail("privacy.export_build_failed", now);
        var request = PrivacyRequest.Request(package.ActorId, PrivacyRequestType.DataExport, now.AddDays(-1));
        var openPackage = DataExportPackage.Begin(package.ActorId, request.Id, now.AddDays(-1));

        await using (var db = Db())
        {
            db.PrivacyRequests.Add(request);
            db.DataExportPackages.AddRange(package, openPackage);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var rows = await new DataExportPackageOperatorReader(read).GetAsync(now.AddDays(-30), 200, default);

        Assert.False(rows.Single(r => r.PackageId == package.Id.Value).RequestOpen);
        var open = rows.Single(r => r.PackageId == openPackage.Id.Value);
        Assert.True(open.RequestOpen);
        Assert.Null(open.SubjectEmail);
    }
}
