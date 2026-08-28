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
/// #4617, against a REAL database because none of what it claims is visible anywhere else.
/// </summary>
/// <remarks>
/// Three things in particular. The at-most-one-package-per-request rule is held by an INDEX, and the
/// handler check in front of it is exactly what a race gets around — so a test that only drove the
/// handler would pass against a database with no index at all. The delivery link is a nullable complex
/// property, which either round-trips as five columns or silently does not. And the use budget is held by
/// <c>xmin</c>: two simultaneous downloads is the case it exists for, and an in-memory fake cannot lose a
/// race it does not have.
/// </remarks>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class DataExportPackagePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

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

    // "public" mirrors this context's own DI registration, which pins the migrations-history table there.
    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(_interceptor)
            .Options;

    private PlatformDbContext Db() => new(Options());

    private static PrivacyRequestId ARequest() => new(Guid.NewGuid());

    private async Task<BuiltDataExportPackage> BuildAsync(PlatformDbContext db, PrivacyRequestId request, string reference)
    {
        var built = await new BuildDataExportPackageHandler(
                new DataExportPackageRepository(db), new NullPrivacyExportStore())
            .HandleAsync(new BuildDataExportPackageCommand(Actor, request, reference), default);

        Assert.NotNull(built);
        return built;
    }

    [Fact]
    public async Task ABuiltPackage_RoundTripsWithItsWholeDeliveryLink()
    {
        var request = ARequest();
        string token;

        await using (var db = Db())
        {
            token = (await BuildAsync(db, request, "archive-key")).Token;
        }

        await using (var db = Db())
        {
            var stored = await db.DataExportPackages.SingleAsync();
            Assert.NotNull(stored.DeliveryLink);
            var link = stored.DeliveryLink.Value;

            Assert.Equal(DataExportPackageStatus.Built, stored.Status);
            Assert.Equal("archive-key", stored.ArtifactRef);
            Assert.Equal(request, stored.PrivacyRequestId);
            Assert.Equal(token, link.Token);
            Assert.Equal(DataExportDeliveryLink.UseBudget, link.MaxUses);
            Assert.Equal(0, link.UseCount);
            Assert.Null(link.LastUsedAtUtc);
            Assert.True(link.IsUsable(DateTimeOffset.UtcNow));
        }
    }

    // The status is persisted as a STRING, which is what lets a member be added to the enum without
    // relabelling stored rows. Read as raw SQL, because reading it back through EF would answer with
    // whatever the converter does and could not tell an ordinal column from a string one.
    [Fact]
    public async Task TheStatus_IsStoredAsItsName()
    {
        await using (var db = Db())
        {
            await BuildAsync(db, ARequest(), "archive-key");
        }

        await using (var db = Db())
        {
            var stored = await db.Database
                .SqlQuery<string>($"SELECT status AS \"Value\" FROM platform.data_export_packages")
                .ToListAsync();

            Assert.Equal([nameof(DataExportPackageStatus.Built)], stored);
        }
    }

    // The race the handler check cannot cover: two deliveries of DataExportRequested that both read
    // before either writes. Without the index the actor ends up with two assembled dossiers and two live
    // links — the outcome Build's second-call refusal exists to prevent, arriving around it.
    [Fact]
    public async Task TwoPackagesForOneRequest_AreRefusedByTheDatabase()
    {
        var request = ARequest();

        await using (var db = Db())
        {
            await BuildAsync(db, request, "first-archive");
        }

        await using (var db = Db())
        {
            var repository = new DataExportPackageRepository(db);
            var now = DateTimeOffset.UtcNow;
            var second = DataExportPackage.Begin(Actor, request, now);
            second.Build("second-archive", DataExportDeliveryLink.Issue("another-token", now), now);
            await repository.AddAsync(second, default);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => repository.SaveChangesAsync(default));
            Assert.Equal("privacy.export_package_already_exists", error.Message);
        }

        await using (var verify = Db())
            Assert.Equal(1, await verify.DataExportPackages.CountAsync(p => p.PrivacyRequestId == request));
    }

    /// <summary>Two simultaneous downloads spend two uses, not one — and raise two audit events, not three.</summary>
    /// <remarks>
    /// The second half is the one worth having. The retry re-runs <c>ConsumeLink</c>, and the losing
    /// attempt's <c>DataExportLinkConsumed</c> was already drained into the change tracker by the outbox
    /// interceptor before the concurrency exception was raised. Left there, the winning commit would write
    /// an event for a use that never happened — over-counting the very audit trail the retry exists to
    /// keep exact, and doing it invisibly.
    /// </remarks>
    [Fact]
    public async Task TwoSimultaneousDownloads_SpendTwoUsesAndRecordTwo()
    {
        BuiltDataExportPackage built;
        await using (var db = Db())
            built = await BuildAsync(db, ARequest(), "archive-key");

        var consumedBefore = await CountConsumedEventsAsync();

        await using var loser = Db();
        var handler = new ConsumeDataExportLinkHandler(new DataExportPackageRepository(loser));

        // The loser reads first…
        var package = await loser.DataExportPackages.SingleAsync(p => p.Id == built.PackageId);
        Assert.Equal(0, package.DeliveryLink!.Value.UseCount);

        // …the winner reads, consumes and commits in between…
        await using (var winner = Db())
        {
            await new ConsumeDataExportLinkHandler(new DataExportPackageRepository(winner))
                .HandleAsync(new ConsumeDataExportLinkCommand(built.PackageId, built.Token), default);
        }

        // …and the loser's own consume then loses the xmin race, re-reads, and spends the SECOND use.
        var reference = await handler.HandleAsync(new ConsumeDataExportLinkCommand(built.PackageId, built.Token), default);

        Assert.Equal("archive-key", reference);

        await using (var verify = Db())
        {
            var stored = await verify.DataExportPackages.SingleAsync(p => p.Id == built.PackageId);
            Assert.Equal(2, stored.DeliveryLink!.Value.UseCount);
        }

        Assert.Equal(consumedBefore + 2, await CountConsumedEventsAsync());
    }

    // Five uses is an owner ruling, and it has to hold against real rows rather than only against a
    // caller that waits its turn.
    [Fact]
    public async Task TheUseBudget_RunsOutAfterFiveDownloads()
    {
        BuiltDataExportPackage built;
        await using (var db = Db())
            built = await BuildAsync(db, ARequest(), "archive-key");

        for (var use = 0; use < DataExportDeliveryLink.UseBudget; use++)
        {
            await using var db = Db();
            await new ConsumeDataExportLinkHandler(new DataExportPackageRepository(db))
                .HandleAsync(new ConsumeDataExportLinkCommand(built.PackageId, built.Token), default);
        }

        await using (var db = Db())
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new ConsumeDataExportLinkHandler(new DataExportPackageRepository(db))
                    .HandleAsync(new ConsumeDataExportLinkCommand(built.PackageId, built.Token), default));

            Assert.Equal("privacy.export_link_exhausted", error.Message);
        }
    }

    // Assembly failed before anything was stored: there is no package to name, and the operator picking
    // the request out of the queue needs the reason. The row is written by Fail itself.
    [Fact]
    public async Task AFailureWithNoPackageYet_IsStoredWithItsReason()
    {
        var request = ARequest();

        await using (var db = Db())
        {
            await new FailDataExportPackageHandler(new DataExportPackageRepository(db))
                .HandleAsync(new FailDataExportPackageCommand(Actor, request, "crm.did_not_answer"), default);
        }

        await using (var db = Db())
        {
            var stored = await db.DataExportPackages.SingleAsync(p => p.PrivacyRequestId == request);
            Assert.Equal(DataExportPackageStatus.Failed, stored.Status);
            Assert.Equal("crm.did_not_answer", stored.FailureReason);
            Assert.Null(stored.ArtifactRef);
            Assert.Null(stored.DeliveryLink);
        }
    }

    // #4666 — the sweep's own population query, against a REAL database rather than the in-memory fake:
    // the expiry test reads DeliveryLink, a nullable complex property, and this is the one place that
    // proves it actually translates into SQL rather than a query EF silently evaluates on the client (or
    // cannot evaluate at all).
    [Fact]
    public async Task GetExpiredWithArtifactAsync_ReturnsOnlyThePackageWhoseLinkHasExpired()
    {
        // Both links are minted from the real clock (Build always reads DateTimeOffset.UtcNow), so the
        // only reliable way to get one expired and one live is to read the FIRST package's actual expiry
        // back and sweep one tick past it — strictly before the second package's own expiry, which was
        // minted later still.
        DateTimeOffset expiredLinkExpiresAt;

        await using (var db = Db())
        {
            await BuildAsync(db, ARequest(), "expired-archive");
            expiredLinkExpiresAt = (await db.DataExportPackages
                    .SingleAsync(p => p.ArtifactRef == "expired-archive"))
                .DeliveryLink!.Value.ExpiresAtUtc;
        }

        await using (var db = Db())
            await BuildAsync(db, ARequest(), "live-archive");

        await using var repository = Db();
        var sweepAt = expiredLinkExpiresAt.AddTicks(1);
        var expired = await new DataExportPackageRepository(repository)
            .GetExpiredWithArtifactAsync(sweepAt, batchSize: 200, default);

        var reference = Assert.Single(expired).ArtifactRef;
        Assert.Equal("expired-archive", reference);
    }

    // The collection call itself, against a real row: the archive is gone, the reference cleared, and the
    // row survives — status, the built stamp, everything — as the audit trail the task's DoD requires.
    [Fact]
    public async Task Collect_OnAnExpiredPackage_ClearsTheArtifactRefAndKeepsTheRow()
    {
        var request = ARequest();
        DateTimeOffset linkExpiresAt;

        await using (var db = Db())
        {
            await BuildAsync(db, request, "expired-archive");
            linkExpiresAt = (await db.DataExportPackages.SingleAsync(p => p.PrivacyRequestId == request))
                .DeliveryLink!.Value.ExpiresAtUtc;
        }

        var collectAt = linkExpiresAt.AddTicks(1);

        await using (var db = Db())
        {
            var repository = new DataExportPackageRepository(db);
            var expired = await repository.GetExpiredWithArtifactAsync(collectAt, batchSize: 200, default);
            var package = Assert.Single(expired);

            package.Collect(collectAt);
            await repository.SaveChangesAsync(default);
        }

        await using (var verify = Db())
        {
            var stored = await verify.DataExportPackages.SingleAsync(p => p.PrivacyRequestId == request);
            Assert.Null(stored.ArtifactRef);
            Assert.Equal(DataExportPackageStatus.Built, stored.Status);
            Assert.NotNull(stored.BuiltAtUtc);
        }
    }

    private async Task<int> CountConsumedEventsAsync()
    {
        await using var db = Db();
        var eventType = typeof(DataExportLinkConsumed).FullName!;
        return await db.Set<OutboxMessage>().CountAsync(m => m.EventType == eventType);
    }

    // The store is not what these tests are about — the archive's round trip is proved against the real
    // filesystem adapter in FilesystemPrivacyExportStoreTests, in a gate that runs everywhere.
    private sealed class NullPrivacyExportStore : IPrivacyExportStore
    {
        public Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default)
            => Task.FromResult<byte[]?>(null);

        public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
