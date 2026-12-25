// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #12385 — monobank does not redeliver a callback it was answered 200 for, and the status sweep asks only about Pending rows. A live
// callback whose every save loses must therefore be queued, or the money is nowhere. Against a real database: the loss is PostgreSQL's
// own xmin rejecting a stale UPDATE, and a fake repository keeps the in-memory change a lost save would have thrown away.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class MonobankCallbackLostRaceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Invoice = "inv-12385";
    private const string Body = """{"invoiceId":"inv-12385","status":"success"}""";

    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset At = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_mono_lost_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
        await OutboxSchema.EnsureCreatedAsync(_connectionString);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System))
            .Options;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALiveSuccessThatLosesEverySave_IsQueued_AndTheReplayPutsItOnTheLedger(bool acceptedByHand)
    {
        await using (var seed = new PaymentsDbContext(Options()))
        {
            var order = Order.Create(
                Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "order-12385", 10000, "Хатха-йога", At);
            seed.Orders.Add(order);
            var payment = Payment.Create(
                Tenant, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), "order-12385", 10000, "Хатха-йога", provider: PaymentProvider.Monobank);
            payment.AttachMonobankInvoice(new MonobankInvoiceId(Invoice), "https://page", At);
            if (acceptedByHand)
                payment.Accept("pos", At);
            seed.Payments.Add(payment);
            await seed.SaveChangesAsync();
        }

        var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
        credentials.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential("token", false, null));
        var signature = Substitute.For<IMonobankSignatureService>();
        signature.VerifySignatureAsync(default!, default!, default!, default).ReturnsForAnyArgs(true);
        var encryption = Substitute.For<ICredentialEncryptionService>();
        encryption.Encrypt(default!, default!).ReturnsForAnyArgs(call => call.ArgAt<string>(0));
        encryption.Decrypt(default!, default!).ReturnsForAnyArgs(call => call.ArgAt<string>(0));
        SaveStoredPaymentMethodHandler Cards(PaymentsDbContext ctx)
            => new(new StoredPaymentMethodRepository(ctx), encryption, Substitute.For<IProviderTokenHasher>());

        await using (var ctx = new PaymentsDbContext(
            new DbContextOptionsBuilder<PaymentsDbContext>(Options()).AddInterceptors(new RivalWriter(Options())).Options))
        {
            await new ProcessMonobankCallbackHandler(
                    new PaymentRepository(ctx), new OrderRepository(ctx), credentials, signature, Cards(ctx),
                    new QueuedMonobankCallbackRepository(ctx), encryption, NullLogger<ProcessMonobankCallbackHandler>.Instance)
                .HandleAsync(new ProcessMonobankCallbackCommand(Invoice, "success", null, Body, "sig"), CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var replayed = await new ReconcileMonobankInvoicesHandler(
                    new PaymentRepository(ctx), new OrderRepository(ctx), Substitute.For<IMonobankApiClient>(), credentials,
                    new QueuedMonobankCallbackRepository(ctx), encryption, signature, Cards(ctx),
                    NullLogger<ReconcileMonobankInvoicesHandler>.Instance)
                .HandleReplayAsync(new ReplayQueuedMonobankCallbacksCommand(DateTimeOffset.MaxValue, TimeSpan.MaxValue), CancellationToken.None);
            Assert.Equal(1, replayed);
        }

        await using var reader = new PaymentsDbContext(Options());
        var rows = await reader.Payments.Where(p => p.TenantId == Tenant).OrderBy(p => p.Status).ToListAsync();
        var online = Assert.Single(rows, p => p.MonobankInvoiceId is not null);
        if (acceptedByHand)
        {
            Assert.Equal((PaymentStatus.RefundOwed, RefundOwedReason.PaidTwice), (online.Status, online.RefundReason));
            Assert.Single(rows, p => p.Status == PaymentStatus.Accepted && p.AcceptedMethod == "pos");
        }
        else
        {
            Assert.Equal(PaymentStatus.Completed, Assert.Single(rows).Status);
        }
    }

    // #12396 — the same loss on the status-query side. Its answer carries no signature, so what is queued is the question, not the answer.
    // `acceptOnSave` is the save of a changed payment the host's manual accept slips in front of: the sweep's first, or its retry.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ASweptSuccessThatLosesToAHandAccept_IsAskedAgain_AndThePaymentIsOnTheLedger(int acceptOnSave)
    {
        await using (var seed = new PaymentsDbContext(Options()))
        {
            var order = Order.Create(
                Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "order-12396", 10000, "Хатха-йога", At);
            seed.Orders.Add(order);
            var payment = Payment.Create(
                Tenant, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), "order-12396", 10000, "Хатха-йога", provider: PaymentProvider.Monobank);
            payment.AttachMonobankInvoice(new MonobankInvoiceId(Invoice), "https://page", At);
            seed.Payments.Add(payment);
            await seed.SaveChangesAsync();
        }

        var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
        credentials.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential("token", false, null));
        var api = Substitute.For<IMonobankApiClient>();
        api.GetInvoiceStatusAsync(default!, default!, default).ReturnsForAnyArgs(new MonobankInvoiceStatusResult("success", null, Body));

        ReconcileMonobankInvoicesHandler Handler(PaymentsDbContext ctx) => new(
            new PaymentRepository(ctx), new OrderRepository(ctx), api, credentials, new QueuedMonobankCallbackRepository(ctx),
            Substitute.For<ICredentialEncryptionService>(), Substitute.For<IMonobankSignatureService>(),
            new SaveStoredPaymentMethodHandler(new StoredPaymentMethodRepository(ctx), Substitute.For<ICredentialEncryptionService>(), Substitute.For<IProviderTokenHasher>()),
            NullLogger<ReconcileMonobankInvoicesHandler>.Instance);

        // The payment's CreatedAt is the real clock, so the sweep is asked from the far future over a window that reaches back past it.
        var now = DateTimeOffset.MaxValue;
        await using (var ctx = new PaymentsDbContext(
            new DbContextOptionsBuilder<PaymentsDbContext>(Options()).AddInterceptors(new RivalWriter(Options(), acceptOnSave)).Options))
        {
            await Handler(ctx).HandleAsync(new ReconcileMonobankInvoicesCommand(now, TimeSpan.Zero, now - DateTimeOffset.UnixEpoch), CancellationToken.None);
        }

        // A replay that loses too keeps the question, and does not queue a second one.
        await using (var ctx = new PaymentsDbContext(
            new DbContextOptionsBuilder<PaymentsDbContext>(Options()).AddInterceptors(new RivalWriter(Options())).Options))
        {
            Assert.Equal(0, await Handler(ctx).HandleReplayAsync(new ReplayQueuedMonobankCallbacksCommand(now, TimeSpan.FromDays(1)), CancellationToken.None));
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var question = Assert.Single(await ctx.QueuedMonobankCallbacks.ToListAsync());
            Assert.Equal((QueuedCallbackStatus.Pending, true), (question.Status, question.IsStatusRecheck));
            // It takes none of the places the cap keeps for monobank's own deliveries.
            Assert.Equal(0, await new QueuedMonobankCallbackRepository(ctx).CountAsync(Tenant, new MonobankInvoiceId(Invoice), false, CancellationToken.None));
            Assert.Equal(1, await Handler(ctx).HandleReplayAsync(new ReplayQueuedMonobankCallbacksCommand(now, TimeSpan.FromDays(1)), CancellationToken.None));
        }

        await using var reader = new PaymentsDbContext(Options());
        var rows = await reader.Payments.Where(p => p.TenantId == Tenant).ToListAsync();
        var online = Assert.Single(rows, p => p.MonobankInvoiceId is not null);
        Assert.Equal((PaymentStatus.RefundOwed, RefundOwedReason.PaidTwice), (online.Status, online.RefundReason));
        Assert.Single(rows, p => p.Status == PaymentStatus.Accepted && p.AcceptedMethod == "pos");
    }

    // Another writer gets in before every save of a changed payment, so PostgreSQL refuses each of them.
    private sealed class RivalWriter(DbContextOptions<PaymentsDbContext> options, int? acceptOnSave = null) : SaveChangesInterceptor
    {
        private int _saves;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<Payment>().Any(e => e.State == EntityState.Modified))
            {
                await using var rival = new PaymentsDbContext(options);
                if (++_saves == acceptOnSave)
                {
                    (await rival.Payments.SingleAsync(cancellationToken)).Accept("pos", At);
                    await rival.SaveChangesAsync(cancellationToken);
                }
                else
                {
                    await rival.Payments.ExecuteUpdateAsync(set => set.SetProperty(p => p.Description, p => p.Description), cancellationToken);
                }
            }

            return result;
        }
    }
}
