// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #4601 — the INV-PAY-012 count against a REAL database, because the half this bug turns on is a
// PREDICATE, and a fake repository answers a predicate the production query never runs. Both markers the
// count now reads (MonobankInvoiceId, PosOperationToken) are value objects behind a value converter, and
// whether `!= null` over one of those reaches Postgres as `IS NOT NULL` — or throws at translation time —
// is not a question an in-memory List.Count can be asked.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class BlockingPendingCountPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_blocking_pending_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task AnUnprovenCredential_IsBlockedOnlyByAttemptsTheProviderAcknowledged()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var payee = ConnectionOwner.Studio(tenant);
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            // Two LiqPay attempts stranded exactly as the staging run stranded them: the row is written
            // when the checkout form is generated, so LiqPay rejecting the key at the door leaves a
            // Pending row it never saw.
            foreach (var reference in new[] { "booking-liqpay-1", "booking-liqpay-2" })
            {
                var order = Order.Create(tenant, payee, client, reference, 30000, "Хатха-йога", DateTimeOffset.UtcNow);
                ctx.Orders.Add(order);
                ctx.Payments.Add(Payment.Create(
                    tenant, order.Id, client, reference, 30000, "Хатха-йога", provider: PaymentProvider.LiqPay));
            }

            // A monobank attempt the provider DID take — it minted the invoice.
            var monoOrder = Order.Create(tenant, payee, client, "booking-mono", 30000, "Хатха-йога", DateTimeOffset.UtcNow);
            ctx.Orders.Add(monoOrder);
            var monoPayment = Payment.Create(
                tenant, monoOrder.Id, client, "booking-mono", 30000, "Хатха-йога", provider: PaymentProvider.Monobank);
            monoPayment.AttachMonobankInvoice(new MonobankInvoiceId("inv-1"), "https://pay.monobank.ua/inv-1", DateTimeOffset.UtcNow);
            ctx.Payments.Add(monoPayment);

            // A settled POS charge with a refund attempt in flight against it — no invoice, no token on the
            // refund row itself.
            var refundedOrder = Order.Create(tenant, payee, client, "booking-refund", 30000, "Хатха-йога", DateTimeOffset.UtcNow);
            ctx.Orders.Add(refundedOrder);
            var charge = Payment.Create(
                tenant, refundedOrder.Id, client, "booking-refund", 30000, "Хатха-йога",
                provider: PaymentProvider.PrivatBankTerminal);
            charge.MarkCompleted("{}", DateTimeOffset.UtcNow);
            ctx.Payments.Add(charge);
            ctx.Payments.Add(Payment.CreateRefundAttempt(
                tenant, refundedOrder.Id, charge, 30000, "booking-refund-r1", "client_cancelled", DateTimeOffset.UtcNow));

            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repository = new PaymentRepository(ctx);

            Assert.Equal(0, await repository.CountBlockingPendingForPayeeAsync(
                payee, PaymentProvider.LiqPay, credentialProven: false, CancellationToken.None));

            // The same rows, once the provider has proved it accepts this credential: in flight again.
            Assert.Equal(2, await repository.CountBlockingPendingForPayeeAsync(
                payee, PaymentProvider.LiqPay, credentialProven: true, CancellationToken.None));

            // And an acknowledged attempt blocks whether or not a callback has ever validated — this is
            // what keeps "unproven" from reading as "unguarded".
            Assert.Equal(1, await repository.CountBlockingPendingForPayeeAsync(
                payee, PaymentProvider.Monobank, credentialProven: false, CancellationToken.None));

            // A refund in flight blocks for the same reason and carries no acknowledgement marker of its
            // own: it is a call already made to the provider, and rotation is what clears the stamp.
            Assert.Equal(1, await repository.CountBlockingPendingForPayeeAsync(
                payee, PaymentProvider.PrivatBankTerminal, credentialProven: false, CancellationToken.None));
        }
    }

    // The whole recovery, driven through the production handler against the same database: two stranded
    // LiqPay rows present, and the host's «Оновити токен» goes through. This is the action the staging
    // host was refused — a fake repository could not have caught it, because the refusal came from a
    // query over rows a fake does not hold.
    [Fact]
    public async Task AHostRotatesAwayFromAKeyTheProviderRejected_WhileTheStrandedRowsAreStillPending()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var payee = ConnectionOwner.Studio(tenant);
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            ctx.PaymentProviderConnections.Add(PaymentProviderConnection.Connect(
                payee, PaymentProvider.LiqPay, new ProviderCredential("enc:rejected-key"),
                payoutDestination: null, Guid.NewGuid(), DateTimeOffset.UtcNow));

            foreach (var reference in new[] { "booking-liqpay-1", "booking-liqpay-2" })
            {
                var order = Order.Create(tenant, payee, client, reference, 30000, "Хатха-йога", DateTimeOffset.UtcNow);
                ctx.Orders.Add(order);
                ctx.Payments.Add(Payment.Create(
                    tenant, order.Id, client, reference, 30000, "Хатха-йога", provider: PaymentProvider.LiqPay));
            }

            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            await new RotatePaymentProviderCredentialHandler(
                    new PaymentProviderConnectionRepository(ctx), new PassthroughEncryption(), new PaymentRepository(ctx))
                .HandleAsync(
                    new RotatePaymentProviderCredentialCommand(payee, PaymentProvider.LiqPay, "working-key"),
                    CancellationToken.None);
        }

        await using (var readBack = new PaymentsDbContext(Options()))
        {
            var connection = await new PaymentProviderConnectionRepository(readBack)
                .FindAsync(payee, PaymentProvider.LiqPay, CancellationToken.None);

            Assert.Equal(2, connection!.CredentialVersion);
            Assert.Contains("working-key", connection.CredentialRef.CipherText);

            // The rows are untouched by the rotation — they are still in flight as far as anything else is
            // concerned, and the 24h sweep is still what ends them.
            Assert.Equal(2, await readBack.Payments.CountAsync(p => p.Status == PaymentStatus.Pending));
        }
    }
}

// Encryption is not what this test is about, and DataProtection would drag a key ring into it.
file sealed class PassthroughEncryption : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, ConnectionOwner owner) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, ConnectionOwner owner) => ciphertext.Replace("enc:", string.Empty);
}
