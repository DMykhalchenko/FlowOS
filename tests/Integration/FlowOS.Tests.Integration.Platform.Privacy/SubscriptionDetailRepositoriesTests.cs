// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #5983 — the two repository reads the invoice detail's query composes, against a real database: EF's
/// translation of an ordered, capped query and Npgsql's unique-index-backed idempotency ledger are both
/// things a fake repository cannot get wrong the way the real one can.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class SubscriptionDetailRepositoriesTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
    private const string ADocumentSha256 = "53a3e43502b80d90a05ebdbd77ca82e78f8b300bdfb741595bd82fc537dacd81";

    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"platform_subscription_detail_{Guid.NewGuid():N}";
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
    public async Task ListBySubscriptionId_ReturnsOnlyThisSubscriptionsRequests_NewestFirst()
    {
        var subject = SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid()));
        var subscriptionId = SubscriptionId.New();
        var otherSubscriptionId = SubscriptionId.New();
        var signer = new SigningIdentity("Test Signer", SignerRole.AccountHolder, null);

        var older = DocumentSigningRequest.Request(
            subscriptionId, subject, DocumentKind.LicenceContract, 1, signer, null, ADocumentSha256, Now.AddDays(-2));
        var newer = DocumentSigningRequest.Request(
            subscriptionId, subject, DocumentKind.LicenceContract, 1, signer, null, ADocumentSha256, Now.AddDays(-1));
        var someoneElses = DocumentSigningRequest.Request(
            otherSubscriptionId, subject, DocumentKind.LicenceContract, 1, signer, null, ADocumentSha256, Now);

        await using (var db = Db())
        {
            db.DocumentSigningRequests.AddRange(older, newer, someoneElses);
            await db.SaveChangesAsync();
        }

        await using var reader = Db();
        var repository = new DocumentSigningRequestRepository(reader);

        var result = await repository.ListBySubscriptionIdAsync(subscriptionId, 100, CancellationToken.None);

        Assert.Equal([newer.Id, older.Id], result.Select(r => r.Id));
    }

    [Fact]
    public async Task ListBySubscriptionId_RespectsTheCallersLimit()
    {
        var subject = SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid()));
        var subscriptionId = SubscriptionId.New();
        var signer = new SigningIdentity("Test Signer", SignerRole.AccountHolder, null);

        await using (var db = Db())
        {
            for (var i = 0; i < 5; i++)
            {
                db.DocumentSigningRequests.Add(DocumentSigningRequest.Request(
                    subscriptionId, subject, DocumentKind.LicenceContract, 1, signer, null, ADocumentSha256, Now.AddMinutes(i)));
            }
            await db.SaveChangesAsync();
        }

        await using var reader = Db();
        var repository = new DocumentSigningRequestRepository(reader);

        var result = await repository.ListBySubscriptionIdAsync(subscriptionId, 3, CancellationToken.None);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public async Task FindLatestByOrderId_ReturnsTheNewestRecordedStatus_NotTheFirst()
    {
        await using (var db = Db())
        {
            var log = new BillingCallbackLog(db);
            await log.RecordAsync("order-1", "processing", Now.AddMinutes(-5), CancellationToken.None);
            await log.RecordAsync("order-1", "success", Now, CancellationToken.None);
            await log.RecordAsync("order-other", "success", Now, CancellationToken.None);
            await db.SaveChangesAsync();
        }

        await using var reader = Db();
        var result = await new BillingCallbackLog(reader).FindLatestByOrderIdAsync("order-1", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("success", result.Status);
        Assert.Equal(Now, result.ProcessedAt);
    }

    [Fact]
    public async Task FindLatestByOrderId_WhenNothingWasEverRecorded_ReturnsNull()
    {
        await using var reader = Db();

        var result = await new BillingCallbackLog(reader).FindLatestByOrderIdAsync("never-seen", CancellationToken.None);

        Assert.Null(result);
    }
}
