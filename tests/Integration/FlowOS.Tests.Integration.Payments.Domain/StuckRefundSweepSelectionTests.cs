// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #10905 (audit M6) — the stuck-refund sweep reads ONE predicate, and the terminal (Tap-to-Phone) refund has its own sweep with its own handler. Selecting it here as well made
// the sweep warn «no refund provider» for it every tick, and since the expiry sweep stopped reaping refund attempts (H3) nothing ends that. Asserted against the SQL Postgres runs,
// not a fake's copy of the predicate (the reason StuckMonobankInvoiceWindowTests exists for the sibling query).
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class StuckRefundSweepSelectionTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_stuck_refund_sel_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheStuckRefundSweep_ReturnsAPendingProviderRefund_AndNotATapToPhoneRefund()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var payee = ConnectionOwner.Studio(tenant);
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var at = new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

        Guid providerRefund;
        Guid terminalRefund;
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var liqPayOrder = Order.Create(tenant, payee, client, "booking-liqpay", 10000, "Хатха-йога", at);
            var liqPayCharge = Payment.Create(tenant, liqPayOrder.Id, client, "booking-liqpay", 10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
            liqPayCharge.MarkCompleted("{}", at);
            var providerAttempt = Payment.CreateRefundAttempt(tenant, liqPayOrder.Id, liqPayCharge, 10000, "booking-liqpay:refund:1", "host", at);

            var terminalOrder = Order.Create(tenant, payee, client, "booking-t2p", 10000, "Хатха-йога", at);
            var terminalCharge = Payment.Create(tenant, terminalOrder.Id, client, "booking-t2p", 10000, "Хатха-йога", provider: PaymentProvider.MonobankTerminal);
            terminalCharge.InitiatePosCharge(new PosOperationToken("t2p-charge"), at);
            terminalCharge.MarkPosChargeCompleted("bank-ref", at);
            var terminalAttempt = Payment.CreateRefundAttempt(tenant, terminalOrder.Id, terminalCharge, 10000, "booking-t2p:refund:1", "host", at);
            terminalAttempt.InitiatePosRefund(new PosOperationToken("t2p-refund"), at);

            ctx.Orders.AddRange(liqPayOrder, terminalOrder);
            ctx.Payments.AddRange(liqPayCharge, providerAttempt, terminalCharge, terminalAttempt);
            await ctx.SaveChangesAsync();
            providerRefund = providerAttempt.Id.Value;
            terminalRefund = terminalAttempt.Id.Value;
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var stuck = await new PaymentRepository(ctx).GetStuckRefundsAsync(new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero), 50, CancellationToken.None);

            Assert.Contains(stuck, p => p.Id.Value == providerRefund);
            Assert.DoesNotContain(stuck, p => p.Id.Value == terminalRefund);
        }

        // #12401 — the terminal sweep reads the same attempt until it is flagged for the host, and no longer after; the open-ended lower bound is the pass for attempts older than its bands.
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var terminal = await new PaymentRepository(ctx).GetStuckTerminalRefundsAsync(at.AddDays(1), DateTimeOffset.MinValue, 15, CancellationToken.None);
            var attempt = Assert.Single(terminal);
            Assert.Equal(terminalRefund, attempt.Id.Value);

            attempt.MarkRefundUnconfirmed(at.AddDays(1));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
            Assert.Empty(await new PaymentRepository(ctx).GetStuckTerminalRefundsAsync(at.AddDays(1), DateTimeOffset.MinValue, 15, CancellationToken.None));

        // #12415 (D52-X73 п. 2) — flagged, but the bank said «success» and has yet to name the sum: still asked about.
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var flagged = await ctx.Payments.SingleAsync(p => p.PosOperationToken != null && p.Kind == SettlementKind.Refund);
            flagged.RecordRefundSuccessWithoutAmount();
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var again = Assert.Single(await new PaymentRepository(ctx).GetStuckTerminalRefundsAsync(at.AddDays(1), DateTimeOffset.MinValue, 15, CancellationToken.None));
            Assert.Equal(terminalRefund, again.Id.Value);

            again.RecordReportedRefundAmount(9000, DateTimeOffset.UnixEpoch);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
            Assert.Empty(await new PaymentRepository(ctx).GetStuckTerminalRefundsAsync(at.AddDays(1), DateTimeOffset.MinValue, 15, CancellationToken.None));

        // #12438 — closed as never opened, then reported for more: the figure survives the save, so the next request that reads it says nothing again.
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var closed = await ctx.Payments.SingleAsync(p => p.PosOperationToken != null && p.Kind == SettlementKind.Refund);
            closed.MarkRefundRejected("terminal.link_never_used", at.AddDays(2));
            closed.ClearDomainEvents();
            await ctx.SaveChangesAsync();
        }

        for (var read = 0; read < 2; read++)
        {
            await using var ctx = new PaymentsDbContext(Options());
            var closed = await ctx.Payments.SingleAsync(p => p.PosOperationToken != null && p.Kind == SettlementKind.Refund);
            closed.RecordRefundOverReturnedAfterClosure(12000, at.AddDays(3));
            Assert.Equal(read == 0 ? 1 : 0, closed.DomainEvents.Count);
            await ctx.SaveChangesAsync();
        }
    }
}
