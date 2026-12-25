// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

/// <summary>
/// DEC-321 (#7585) — a payment provider's row on <c>/platform/integrations</c>, read across every studio against a real database: the newest
/// settled-or-failed payment of THAT provider, and its failures inside the window. A fake cannot show that a nullable provider column and two
/// nullable maxima translate, nor that another provider's or an old failure is left out.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PlatformAdminPaymentActivityRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_admin_activity_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PaymentsDbContext Db() =>
        new(new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options);

    private async Task SeedAsync(PaymentProvider? provider, DateTimeOffset? completedAt = null, DateTimeOffset? failedAt = null)
    {
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var reference = $"ref-{Guid.NewGuid():N}";
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, reference, 10000, "Хатха-йога", Now.AddDays(-3));
        var payment = Payment.Create(tenant, order.Id, client, reference, 10000, "Хатха-йога", provider: provider);
        if (completedAt is { } completed)
            payment.MarkCompleted("{}", completed);
        if (failedAt is { } failed)
            payment.MarkFailed("declined", "{}", failed);

        await using var db = Db();
        db.Orders.Add(order);
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task TheNewestEventOfThatProvider_AcrossStudios_AndItsFailuresInsideTheWindow()
    {
        await SeedAsync(PaymentProvider.Monobank, completedAt: Now.AddHours(-30));
        await SeedAsync(PaymentProvider.Monobank, failedAt: Now.AddHours(-2));
        await SeedAsync(PaymentProvider.Monobank, failedAt: Now.AddHours(-26)); // before the window
        await SeedAsync(PaymentProvider.LiqPay, completedAt: Now.AddMinutes(-1)); // another provider
        await SeedAsync(PaymentProvider.Monobank); // still pending: no event

        await using var db = Db();
        var activity = await new PlatformAdminPaymentActivityRepository(db).GetActivityAsync(PaymentProvider.Monobank, Now.AddHours(-24), default);

        Assert.Equal(Now.AddHours(-2), activity.LastEventAtUtc);
        Assert.Equal(1, activity.FailuresInWindow);
    }

    [Fact]
    public async Task AProviderThatNeverSettledOrFailed_HasNoEvent_AndNoFailures()
    {
        await SeedAsync(PaymentProvider.LiqPay);
        await SeedAsync(null, completedAt: Now.AddHours(-1)); // a cash payment carries no provider

        await using var db = Db();
        var activity = await new PlatformAdminPaymentActivityRepository(db).GetActivityAsync(PaymentProvider.LiqPay, Now.AddHours(-24), default);

        Assert.Null(activity.LastEventAtUtc);
        Assert.Equal(0, activity.FailuresInWindow);
    }
}
