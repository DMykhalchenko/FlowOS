// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #6243 — Subscription loads two owned collections (AcceptedTerms, Invoices) with every query, which EF
// warns about when no QuerySplittingBehavior is configured. The warning is raised while the query
// COMPILES, so turning it into an exception and running every aggregate-loading method against a real
// Postgres proves each one states its splitting behaviour, and that the aggregate still arrives whole.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class SubscriptionRepositoryQuerySplittingTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_sub_splitting_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(_interceptor)
            .ConfigureWarnings(w => w.Throw(
                RelationalEventId.MultipleCollectionIncludeWarning,
                CoreEventId.RowLimitingOperationWithoutOrderByWarning))
            .Options;

    private PlatformDbContext Db() => new(Options());

    [Fact]
    public async Task EveryAggregateLoad_StatesItsSplittingBehaviour_AndLoadsBothOwnedCollections()
    {
        var now = DateTimeOffset.UtcNow;
        var subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, now, TimeSpan.FromDays(14));
        subscription.RecordTermsAcceptance(
            [
                AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 1, now),
                AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.RefundPolicy, Guid.NewGuid(), 1, now),
            ],
            "order-1", now);
        subscription.IssueInvoice("INV-1", 150_00, now);
        subscription.RecordCharge("order-1", BillingChargePurpose.Capture, 150_00, now);

        await using (var db = Db())
        {
            db.Subscriptions.Add(subscription);
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
            AssertWhole(await new SubscriptionRepository(db).FindBySubjectAsync(subject, default));

        // #12828 — a refund of a charge already stored is an update of its row, not a second one.
        await using (var db = Db())
        {
            var loaded = await new SubscriptionRepository(db).FindBySubjectAsync(subject, default);
            loaded!.RecordChargeRefund("order-1", BillingChargePurpose.Capture, null, null, now);
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
            Assert.Equal(150_00, Assert.Single((await new SubscriptionRepository(db).FindBySubjectAsync(subject, default))!.Charges).RefundedKopecks);

        await using (var db = Db())
            AssertWhole(Assert.Single(await new SubscriptionRepository(db).ListAllAsync(10, default)));

        // A no-card trial past its end is exactly what this sweep returns.
        await using (var db = Db())
            AssertWhole(Assert.Single(await new SubscriptionRepository(db).FindTrialsToExpireAsync(now.AddDays(15), default)));

        // The row matches none of these three — each call is here for the query it compiles.
        await using (var db = Db())
        {
            var repository = new SubscriptionRepository(db);
            Assert.Empty(await repository.FindDueForChargeAsync(now.AddDays(15), default));
            Assert.Empty(await repository.FindStuckInFlightAsync(now, default));
            Assert.Empty(await repository.FindDueForCancellationAsync(now.AddDays(15), default));
        }
    }

    private static void AssertWhole(Subscription? subscription)
    {
        Assert.NotNull(subscription);
        Assert.Equal(2, subscription!.AcceptedTerms.Count);
        Assert.Single(subscription.Invoices);
        Assert.Single(subscription.Charges);
    }
}
