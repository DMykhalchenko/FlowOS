// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #11757 — «Оплати» is a window over when a payment was created, but money still owed back is a thing to do, not history: a gift lives half a year, so the refund of an expired one is older than any window.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class RefundOwedOutlivesTheWindowTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset From = Now.AddDays(-90);
    private static readonly DateTimeOffset LongAgo = Now.AddDays(-200);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_refund_owed_window_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ARefundStillOwed_IsListedHoweverOldItIs_ToItsPayeeAlone()
    {
        var studio = TenantId.New();
        var otherStudio = TenantId.New();
        var teacher = ConnectionOwner.Practitioner(PlatformActorId.New());

        await using (var seed = new PaymentsDbContext(Options()))
        {
            Add(seed, studio, ConnectionOwner.Studio(studio), "owed-old", LongAgo, Status.Owed);
            Add(seed, studio, ConnectionOwner.Studio(studio), "settled-old", LongAgo, Status.Settled);
            Add(seed, studio, ConnectionOwner.Studio(studio), "returned-old", LongAgo, Status.Returned);
            Add(seed, studio, ConnectionOwner.Studio(studio), "settled-recent", Now.AddDays(-5), Status.Settled);
            Add(seed, studio, teacher, "teacher-owed-old", LongAgo, Status.Owed);
            Add(seed, otherStudio, ConnectionOwner.Studio(otherStudio), "other-owed-old", LongAgo, Status.Owed);
            await seed.SaveChangesAsync();
        }

        await using var ctx = new PaymentsDbContext(Options());
        var repository = new PaymentRepository(ctx);

        var studioRows = await repository.GetByTenantInWindowAsync(studio, From, Now, CancellationToken.None);
        var teacherRows = await repository.GetByPayeeInWindowAsync(teacher, From, Now, CancellationToken.None);

        Assert.Equal(["settled-recent", "owed-old"], studioRows.Select(p => p.ProviderOrderRef));
        Assert.Equal(["teacher-owed-old"], teacherRows.Select(p => p.ProviderOrderRef));
    }

    private enum Status { Settled, Owed, Returned }

    private static void Add(PaymentsDbContext db, TenantId tenant, ConnectionOwner payee, string reference, DateTimeOffset createdAt, Status status)
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(tenant, payee, client, $"booking-{reference}", 10000, reference, createdAt);
        var payment = Payment.Create(tenant, order.Id, client, reference, 10000, reference, provider: PaymentProvider.LiqPay);
        payment.MarkCompleted("callback", createdAt);
        if (status is Status.Owed or Status.Returned)
            payment.MarkRefundOwed(RefundOwedReason.GiftNotActivated, Now);
        if (status is Status.Returned)
            payment.MarkRefunded("returned", Now);

        db.Orders.Add(order);
        db.Payments.Add(payment);
        // The aggregate stamps CreatedAt from the real clock; the window is over that column.
        db.Entry(payment).Property(p => p.CreatedAt).CurrentValue = createdAt;
    }
}
