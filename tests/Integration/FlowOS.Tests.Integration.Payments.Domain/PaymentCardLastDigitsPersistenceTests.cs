// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #11072 — the column and its mapping against a REAL database: a settled card payment keeps its digits through a reload, and a row that never had any reads back null.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentCardLastDigitsPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_card_digits_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ASettledCardPayment_KeepsItsDigits_AndAnotherRowReadsNone()
    {
        var tenant = TenantId.New();
        var payee = ConnectionOwner.Studio(tenant);
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var now = Anchor;

        Guid withDigits, without;
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var paid = NewPayment(ctx, tenant, payee, client, "card-1");
            paid.MarkCompleted("callback", now);
            paid.RecordCardLastDigits("4417");

            var cash = NewPayment(ctx, tenant, payee, client, "cash-1");
            cash.MarkCompleted("callback", now);

            await ctx.SaveChangesAsync();
            withDigits = paid.Id.Value;
            without = cash.Id.Value;
        }

        await using var read = new PaymentsDbContext(Options());
        var rows = await read.Payments.AsNoTracking().Where(p => p.TenantId == tenant).ToListAsync();
        Assert.Equal("4417", rows.Single(p => p.Id.Value == withDigits).CardLastDigits);
        Assert.Null(rows.Single(p => p.Id.Value == without).CardLastDigits);
    }

    private static Payment NewPayment(PaymentsDbContext ctx, TenantId tenant, ConnectionOwner payee, PaymentClientId client, string reference)
    {
        var order = Order.Create(tenant, payee, client, reference, 30000, "Хатха-йога", Anchor);
        ctx.Orders.Add(order);
        var payment = Payment.Create(tenant, order.Id, client, reference, 30000, "Хатха-йога", provider: PaymentProvider.Monobank);
        ctx.Payments.Add(payment);
        return payment;
    }
}
