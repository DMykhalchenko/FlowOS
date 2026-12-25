// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>#5990's metrics page — a current-state count over <c>Subscriptions</c>, against a real database.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class SubscriptionRepositoryCountsTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_sub_counts_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(_interceptor)
            .Options;

    private PlatformDbContext Db() => new(Options());

    [Fact]
    public async Task CountsEverySubscriptionInThisDatabase_GroupedByItsStatus()
    {
        var now = DateTimeOffset.UtcNow;
        var trialing = Subscription.StartTrial(
            SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro, BillingPeriod.Month, now, TimeSpan.FromDays(14));
        var active = Subscription.StartTrial(
            SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro, BillingPeriod.Month, now, TimeSpan.FromDays(14));
        active.Activate(now, now.AddMonths(1));
        var alsoTrialing = Subscription.StartTrial(
            SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro, BillingPeriod.Month, now, TimeSpan.FromDays(14));

        await using (var db = Db())
        {
            db.Subscriptions.AddRange(trialing, active, alsoTrialing);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var counts = await new SubscriptionRepository(read).CountByStatusAsync(default);

        Assert.Equal(2, counts[SubscriptionStatus.Trialing]);
        Assert.Equal(1, counts[SubscriptionStatus.Active]);
        Assert.False(counts.ContainsKey(SubscriptionStatus.Cancelled));
    }

    // #12093 — the reminder sweep's read: a card on record, and a paid period or trial ending inside the window.
    [Fact]
    public async Task FindsOnlyCardedSubscriptions_EndingInsideTheWindow()
    {
        var now = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
        Subscription Trial(bool carded, int days)
        {
            var sub = Subscription.StartTrial(
                SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro, BillingPeriod.Month, now, TimeSpan.FromDays(days));
            if (carded)
                sub.AttachPaymentMethod(BillingPaymentMethodId.New(), now);
            return sub;
        }

        var paid = Trial(carded: true, days: 14);
        paid.Activate(now, now.AddDays(2));
        var trial = Trial(carded: true, days: 3);
        var tooLate = Trial(carded: true, days: 4);
        var noCard = Trial(carded: false, days: 2);

        await using (var db = Db())
        {
            db.Subscriptions.AddRange(paid, trial, tooLate, noCard);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var found = await new SubscriptionRepository(read).FindCardedEndingBetweenAsync(now, now.AddDays(3), default);

        Assert.Equal(new[] { paid.Id, trial.Id }.OrderBy(i => i.Value), found.Select(s => s.Id).OrderBy(i => i.Value));
    }
}
