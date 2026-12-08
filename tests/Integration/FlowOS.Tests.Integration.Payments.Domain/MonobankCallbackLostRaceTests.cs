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

    public async Task InitializeAsync()
    {
        var databaseName = $"pay_mono_lost_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
        await OutboxSchema.EnsureCreatedAsync(_connectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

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

    // Another writer gets in before every save of a changed payment, so PostgreSQL refuses each of them.
    private sealed class RivalWriter(DbContextOptions<PaymentsDbContext> options) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<Payment>().Any(e => e.State == EntityState.Modified))
            {
                await using var rival = new PaymentsDbContext(options);
                await rival.Payments.ExecuteUpdateAsync(set => set.SetProperty(p => p.Description, p => p.Description), cancellationToken);
            }

            return result;
        }
    }
}
