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
/// #4678, against a REAL database: the selection is a correlated NOT EXISTS across two aggregates'
/// tables (<c>privacy_requests</c> / <c>data_export_packages</c>), which an in-memory fake cannot
/// misrepresent the way a real provider's SQL translation can.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class OrphanedDataExportRequestQueryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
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

    [Fact]
    public async Task FindsAnOpenDataExportRequestWithNoPackageRowAtAll()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var request = PrivacyRequest.Request(actor, PrivacyRequestType.DataExport, DateTimeOffset.UtcNow.AddDays(-3));
        request.ClearDomainEvents();

        await using (var db = Db())
        {
            db.PrivacyRequests.Add(request);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var orphaned = await new PrivacyRequestRepository(read).GetOrphanedDataExportRequestsAsync(50, default);

        var found = Assert.Single(orphaned);
        Assert.Equal(request.Id, found.Id);
        Assert.Equal(actor, found.ActorId);
    }

    [Fact]
    public async Task NeverReturnsARequestThatAlreadyHasAPackage_EvenAFailedOne()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var request = PrivacyRequest.Request(actor, PrivacyRequestType.DataExport, DateTimeOffset.UtcNow.AddDays(-3));
        request.ClearDomainEvents();

        var package = DataExportPackage.Begin(actor, request.Id, DateTimeOffset.UtcNow);
        package.Fail("privacy.export_assembly_failed", DateTimeOffset.UtcNow);
        package.ClearDomainEvents();

        await using (var db = Db())
        {
            db.PrivacyRequests.Add(request);
            db.DataExportPackages.Add(package);
            await db.SaveChangesAsync();
        }

        // The automation TRIED and failed — the request already sits in the operator's queue with a
        // reason. A Failed package still counts as covered; only a total absence of a package means the
        // automation never ran at all.
        await using var read = Db();
        var orphaned = await new PrivacyRequestRepository(read).GetOrphanedDataExportRequestsAsync(50, default);

        Assert.Empty(orphaned);
    }

    [Fact]
    public async Task NeverReturnsARequestThatIsAlreadyCompleted()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var request = PrivacyRequest.Request(actor, PrivacyRequestType.DataExport, DateTimeOffset.UtcNow.AddDays(-3));
        request.Complete("operator@studio.test", "handled manually", DateTimeOffset.UtcNow, "manual-artifact-ref");
        request.ClearDomainEvents();

        await using (var db = Db())
        {
            db.PrivacyRequests.Add(request);
            await db.SaveChangesAsync();
        }

        // No package, but also no longer Requested — the manual fallback already closed it, and the sweep
        // must not reopen a resolved obligation by beginning a redundant automated assembly for it.
        await using var read = Db();
        var orphaned = await new PrivacyRequestRepository(read).GetOrphanedDataExportRequestsAsync(50, default);

        Assert.Empty(orphaned);
    }
}
