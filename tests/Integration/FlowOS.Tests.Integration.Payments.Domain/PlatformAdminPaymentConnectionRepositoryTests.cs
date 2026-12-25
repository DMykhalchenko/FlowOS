// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

/// <summary>
/// #6026 — the operator's cross-tenant payment read against a real database. A fake repository cannot fail on a
/// value-converted <c>Owner</c> predicate or on the projection; and it cannot show that a person's connection
/// whose id happens to equal a studio's is not returned for that studio.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PlatformAdminPaymentConnectionRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 3, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_admin_conn_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PaymentsDbContext Db() =>
        new(new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options);

    private async Task SeedAsync(ConnectionOwner owner, PaymentProvider provider, bool disconnect = false, bool verify = false)
    {
        var connection = PaymentProviderConnection.Connect(
            owner, provider, new ProviderCredential("cipher-secret"), null, Guid.NewGuid(), Now);
        if (verify)
            connection.MarkVerified(Now.AddHours(1));
        if (disconnect)
            connection.Disconnect(Now.AddDays(1));

        await using var db = Db();
        db.PaymentProviderConnections.Add(connection);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ListForStudio_ReturnsOnlyThatStudiosConnections_OneRowPerProvider_WithTheirRecordedState()
    {
        var studio = new TenantId(Guid.NewGuid());
        var other = new TenantId(Guid.NewGuid());
        await SeedAsync(ConnectionOwner.Studio(studio), PaymentProvider.LiqPay, disconnect: true);
        await SeedAsync(ConnectionOwner.Studio(studio), PaymentProvider.Monobank, verify: true);
        await SeedAsync(ConnectionOwner.Studio(other), PaymentProvider.Monobank);

        await using var db = Db();
        var rows = await new PlatformAdminPaymentConnectionRepository(db).ListForStudioAsync(studio.Value, default);

        Assert.Equal([PaymentProvider.Monobank, PaymentProvider.LiqPay], rows.Select(r => r.Provider).ToArray());
        var mono = rows[0];
        Assert.Equal(PaymentProviderConnectionStatus.Connected, mono.Status);
        Assert.Equal(Now.AddHours(1), mono.LastVerifiedAtUtc);
        Assert.Null(mono.DisconnectedAtUtc);
        var liqpay = rows[1];
        Assert.Equal(PaymentProviderConnectionStatus.Disconnected, liqpay.Status);
        Assert.Equal(Now.AddDays(1), liqpay.DisconnectedAtUtc);
        Assert.Null(liqpay.LastVerifiedAtUtc);
    }

    [Fact]
    public async Task ListForStudio_NeverReturnsAPractitionersConnection_EvenWhenTheGuidsCollide()
    {
        var shared = Guid.NewGuid();
        await SeedAsync(ConnectionOwner.Practitioner(PlatformActorId.From(shared)), PaymentProvider.Monobank);

        await using var db = Db();
        var rows = await new PlatformAdminPaymentConnectionRepository(db).ListForStudioAsync(shared, default);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task ListForStudio_ForAStudioWithNoConnection_IsEmpty()
    {
        await using var db = Db();

        Assert.Empty(await new PlatformAdminPaymentConnectionRepository(db).ListForStudioAsync(Guid.NewGuid(), default));
    }
}
