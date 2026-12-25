// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>#12370 — the row version of a subscription against a real database: a writer holding a stale row is refused.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class SubscriptionRepositoryConcurrencyTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_sub_race_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(new DbContextOptionsBuilder<PlatformDbContext>()
        .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
        .AddInterceptors(_interceptor)
        .Options);

    [Fact]
    public async Task ACancellationDecidedOnAStaleRow_DoesNotOverwriteAPaidExtension()
    {
        var subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
        var seeded = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        seeded.Activate(Now, Now.AddMonths(1));
        await using (var db = Db())
        {
            db.Subscriptions.Add(seeded);
            await db.SaveChangesAsync();
        }

        await using var sweepDb = Db();
        var sweep = new SubscriptionRepository(sweepDb);
        var stale = await sweep.FindBySubjectAsync(subject, default);

        await using (var db = Db())
        {
            var paying = new SubscriptionRepository(db);
            (await paying.FindBySubjectAsync(subject, default))!.CompleteExtension(Now);
            await paying.SaveChangesAsync(default);
        }

        stale!.Cancel(Now);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sweep.SaveChangesAsync(default));

        Assert.Equal(SubscriptionConflict.Code, ex.Message);
        var reloaded = await sweep.FindBySubjectAsync(subject, default);
        Assert.Equal(SubscriptionStatus.Active, reloaded!.Status);
        Assert.Equal(Now.AddMonths(2), reloaded.CurrentPeriodEndsAt);
    }
}
