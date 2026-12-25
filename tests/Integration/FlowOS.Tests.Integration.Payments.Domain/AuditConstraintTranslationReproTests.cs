// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// Issue #8696 (from the #8608 audit), AUD-PAYM-007 and AUD-PAYM-008. Each test asserts the documented
// domain error when the database constraint wins the race; before the fix the caller got a raw
// DbUpdateException instead.
//
// The race is made deterministic instead of timed: the competing row is written from a second context at
// the exact point between the handler's read-side check and its insert, which is the window the
// handlers' own comments call TOCTOU.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class AuditConstraintTranslationReproTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_audit_repro_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    [Trait("Finding", "AUD-PAYM-007")]
    public async Task SettleRefund_LosingTheRaceForThePendingRefundSlot_AnswersRefundAlreadyPending()
    {
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, "booking-8608", 10000, "Хатха-йога", new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero));
        var original = Payment.Create(tenant, order.Id, client, "order-8608", 10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        original.MarkCompleted("{}", new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero));
        original.MarkRefundOwed(RefundOwedReason.BookingCancelled, new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero));

        await using (var seed = new PaymentsDbContext(Options()))
        {
            seed.Orders.Add(order);
            seed.Payments.Add(original);
            await seed.SaveChangesAsync();
        }

        await using var ctx = new PaymentsDbContext(Options());
        var registry = new RacingRefundProviderRegistry(async () =>
        {
            await using var rival = new PaymentsDbContext(Options());
            var competitor = Payment.CreateRefundAttempt(
                tenant, order.Id, original, 10000, "order-8608:refund:rival", "host_settled", new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero));
            rival.Payments.Add(competitor);
            await rival.SaveChangesAsync();
        });
        var handler = new SettleRefundHandler(new PaymentRepository(ctx), new OrderRepository(ctx), registry);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SettleRefundCommand(tenant, ConnectionOwner.Studio(tenant), original.Id, null, "host_settled"), CancellationToken.None));

        Assert.Equal("payment.refund_already_pending", ex.Message);
    }

    [Fact]
    [Trait("Finding", "AUD-PAYM-008")]
    public async Task ConnectPaymentProvider_LosingTheRaceForTheFirstConnection_AnswersProviderAlreadyConnected()
    {
        var owner = ConnectionOwner.Studio(TenantId.New());

        await using var ctx = new PaymentsDbContext(Options());
        var repository = new RacingConnectionRepository(new PaymentProviderConnectionRepository(ctx), async () =>
        {
            await using var rival = new PaymentsDbContext(Options());
            rival.PaymentProviderConnections.Add(PaymentProviderConnection.Connect(
                owner, PaymentProvider.LiqPay, new ProviderCredential("rival-cipher"), null, Guid.NewGuid(), new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero)));
            await rival.SaveChangesAsync();
        });
        var handler = new ConnectPaymentProviderHandler(repository, new IdentityEncryption());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new ConnectPaymentProviderCommand(owner, PaymentProvider.LiqPay, "plain", null, Guid.NewGuid()),
                CancellationToken.None));

        Assert.Equal("payment.provider_already_connected", ex.Message);
    }

    private sealed class RacingRefundProviderRegistry(Func<Task> betweenCheckAndInsert) : IRefundProviderRegistry
    {
        public IRefundProvider? For(PaymentProvider? provider)
        {
            betweenCheckAndInsert().GetAwaiter().GetResult();
            return new UnknownOutcomeProvider(provider ?? PaymentProvider.LiqPay);
        }
    }

    private sealed class UnknownOutcomeProvider(PaymentProvider provider) : IRefundProvider
    {
        public PaymentProvider Provider => provider;

        public Task<RefundResult> RefundAsync(RefundReference reference, long amountKopecks, CancellationToken cancellationToken)
            => Task.FromResult(new RefundResult(RefundOutcome.Unknown));

        public Task<RefundResult> CheckStatusAsync(RefundReference reference, CancellationToken cancellationToken)
            => Task.FromResult(new RefundResult(RefundOutcome.Unknown));
    }

    private sealed class RacingConnectionRepository(IPaymentProviderConnectionRepository inner, Func<Task> beforeInsert)
        : IPaymentProviderConnectionRepository
    {
        public Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken cancellationToken)
            => inner.FindAsync(owner, provider, cancellationToken);

        public Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken cancellationToken)
            => inner.GetByOwnerAsync(owner, cancellationToken);

        public async Task AddAsync(PaymentProviderConnection connection, CancellationToken cancellationToken)
        {
            await beforeInsert();
            await inner.AddAsync(connection, cancellationToken);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);
    }

    private sealed class IdentityEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, ConnectionOwner owner) => plaintext;

        public string Decrypt(string ciphertext, ConnectionOwner owner) => ciphertext;
    }
}
