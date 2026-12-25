// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// AUD-PAYM-028 (#9069) — a connection row had no row version, so a credential rotation and a disconnect that loaded
// the same row in two scopes both committed and the last writer silently won (a rotated credential on a row that
// had just been disconnected, or the reverse). `xmin` is PostgreSQL's own system column, so only a real database can
// show the stale UPDATE being refused.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentProviderConnectionConcurrencyTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_conn_concurrency_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TwoWritersOfOneConnection_TheSecondSaveIsRefused()
    {
        var tenant = TenantId.New();
        var owner = ConnectionOwner.Studio(tenant);
        await using (var seed = new PaymentsDbContext(Options()))
        {
            seed.PaymentProviderConnections.Add(PaymentProviderConnection.Connect(
                owner, PaymentProvider.LiqPay, new ProviderCredential("enc:first"), null, Guid.NewGuid(), At));
            await seed.SaveChangesAsync();
        }

        await using var rotateCtx = new PaymentsDbContext(Options());
        await using var disconnectCtx = new PaymentsDbContext(Options());
        var toRotate = await rotateCtx.PaymentProviderConnections.SingleAsync(c => c.Owner.Id == owner.Id);
        var toDisconnect = await disconnectCtx.PaymentProviderConnections.SingleAsync(c => c.Owner.Id == owner.Id);

        toRotate.RotateCredential(new ProviderCredential("enc:second"), At.AddMinutes(1));
        toDisconnect.Disconnect(At.AddMinutes(1));

        await rotateCtx.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => disconnectCtx.SaveChangesAsync());

        await using var read = new PaymentsDbContext(Options());
        var stored = await read.PaymentProviderConnections.SingleAsync(c => c.Owner.Id == owner.Id);
        Assert.Equal(PaymentProviderConnectionStatus.Connected, stored.Status);
    }

    // A review of this change (#12964) found that two payment callbacks of one studio stamp the same row; with the row version
    // the second would throw before its payment was settled. The stamp save now answers false and leaves nothing behind.
    [Fact]
    public async Task TwoStampsOfOneConnection_TheLoserIsToldFalse_AndALaterSaveOfTheSameContextStillWorks()
    {
        var tenant = TenantId.New();
        var owner = ConnectionOwner.Studio(tenant);
        await using (var seed = new PaymentsDbContext(Options()))
        {
            seed.PaymentProviderConnections.Add(PaymentProviderConnection.Connect(
                owner, PaymentProvider.LiqPay, new ProviderCredential("enc:first"), null, Guid.NewGuid(), At));
            await seed.SaveChangesAsync();
        }

        await using var firstCtx = new PaymentsDbContext(Options());
        await using var secondCtx = new PaymentsDbContext(Options());
        var first = new PaymentProviderConnectionRepository(firstCtx);
        var second = new PaymentProviderConnectionRepository(secondCtx);
        var stampedFirst = await first.FindAsync(owner, PaymentProvider.LiqPay, CancellationToken.None);
        var stampedSecond = await second.FindAsync(owner, PaymentProvider.LiqPay, CancellationToken.None);

        stampedFirst!.MarkVerified(At.AddMinutes(1));
        stampedSecond!.MarkVerified(At.AddMinutes(2));

        Assert.True(await first.TrySaveVerificationStampAsync(CancellationToken.None));
        Assert.False(await second.TrySaveVerificationStampAsync(CancellationToken.None));

        Assert.DoesNotContain(secondCtx.ChangeTracker.Entries(), e => e.State is EntityState.Modified or EntityState.Added);
        await secondCtx.SaveChangesAsync();

        await using var read = new PaymentsDbContext(Options());
        var stored = await read.PaymentProviderConnections.SingleAsync(c => c.Owner.Id == owner.Id);
        Assert.Equal(At.AddMinutes(1), stored.LastVerifiedAt);
    }
}
