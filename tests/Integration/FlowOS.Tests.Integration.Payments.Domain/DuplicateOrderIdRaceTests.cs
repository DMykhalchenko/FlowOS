using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Tests.TestKit;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #4612 — two checkouts for the SAME OrderId both pass the handler's existence check (it is a read, and
// nothing serialises the callers between it and the insert) and both reach the commit. The loser trips
// uq_payments_tenant_order_id, and before this fix the DbUpdateException escaped as an unhandled 500.
//
// Against a real database, and it could not be otherwise: the whole claim is about a PostgreSQL unique
// index and the SqlState + constraint name it raises. An in-memory fake would be asserting on a race it
// does not have, against a constraint it does not enforce.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class DuplicateOrderIdRaceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string OrderRef = "order-4612";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_dup_order_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();

        // The outbox table is owned by another module's migration, so this one has to be told to build it.
        await OutboxSchema.EnsureCreatedAsync(_connectionString);
    }

    private async Task<int> OutboxRowCountAsync()
    {
        await using var log = new OutboxDbContext(
            new DbContextOptionsBuilder<OutboxDbContext>().UseNpgsql(_connectionString).Options);
        return await log.Messages.CountAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // THE INTERCEPTOR IS THE POINT, not a detail of the fixture. In production it is attached through DI
    // (the open-generic OutboxOptionsConfiguration), so a hand-built context has none — and without it
    // Payment.Create's PaymentCreated never becomes an outbox row, so the refusal has nothing to drop and
    // the assertion about dropping it passes against code that does not do it. Measured: with a bare
    // options builder, deleting the whole snapshot-and-detach block left every test here green.
    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System))
            .Options;

    private static readonly TenantId Tenant = TenantId.New();

    private static Payment APaymentFor(OrderId orderId, string providerOrderRef) =>
        Payment.Create(
            Tenant, orderId, PaymentClientId.ForCrmClient(Guid.NewGuid()), providerOrderRef,
            10000, "Хатха-йога", provider: PaymentProvider.Monobank);

    private async Task<OrderId> AnOrderAsync()
    {
        await using var ctx = new PaymentsDbContext(Options());
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            OrderRef, 10000, "Хатха-йога", DateTimeOffset.UtcNow);
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();
        return order.Id;
    }

    // THE REGRESSION. Two contexts, as two concurrent requests are: the winner commits, and the loser is
    // told it lost instead of throwing a DbUpdateException at a caller that has nothing to do with EF.
    [Fact]
    public async Task TheLoserOfADuplicateOrderIdRace_IsToldItLost_RatherThanThrowing()
    {
        var orderId = await AnOrderAsync();

        await using var winner = new PaymentsDbContext(Options());
        await using var loser = new PaymentsDbContext(Options());

        // Both add BEFORE either commits — the interleaving the race actually has. Adding the loser after
        // the winner's commit would still trip the index, but through a sequence no request pair produces.
        var winnersPayment = APaymentFor(orderId, OrderRef);
        var losersPayment = APaymentFor(orderId, OrderRef);
        await new PaymentRepository(winner).AddAsync(winnersPayment, CancellationToken.None);
        await new PaymentRepository(loser).AddAsync(losersPayment, CancellationToken.None);

        Assert.True(await new PaymentRepository(winner).TrySaveChangesAsync(winnersPayment, CancellationToken.None));
        Assert.False(await new PaymentRepository(loser).TrySaveChangesAsync(losersPayment, CancellationToken.None));

        // One row, and it is the winner's.
        await using var reader = new PaymentsDbContext(Options());
        var stored = await reader.Payments.Where(p => p.TenantId == Tenant).ToListAsync();
        Assert.Single(stored);
    }

    // The control, and without it every assertion above is satisfied by a method that always answers
    // false. An insert that breaks no index must commit and say so.
    [Fact]
    public async Task AnInsertThatCollidesWithNothing_Commits()
    {
        var orderId = await AnOrderAsync();

        await using var ctx = new PaymentsDbContext(Options());
        var payment = APaymentFor(orderId, "order-4612-unique");
        await new PaymentRepository(ctx).AddAsync(payment, CancellationToken.None);

        Assert.True(await new PaymentRepository(ctx).TrySaveChangesAsync(payment, CancellationToken.None));
    }

    // #6396 (DEC-150) — a desk settlement past the first derives its ref from the desk rows already recorded, so two
    // taps that read the same state derive the SAME ref, and this index is what keeps the second off the ledger. The
    // bare ref is held (the online attempt), as in the case the rule exists for. The control is the next derived ref,
    // which a sequential second payment takes and which must commit — or a ref that always collided would pass too.
    [Fact]
    public async Task TwoDeskSettlementsDerivedFromTheSameState_Collide_AndTheNextOneCommits()
    {
        var orderId = await AnOrderAsync();
        await using (var attempt = new PaymentsDbContext(Options()))
        {
            var online = APaymentFor(orderId, OrderRef);
            await new PaymentRepository(attempt).AddAsync(online, CancellationToken.None);
            Assert.True(await new PaymentRepository(attempt).TrySaveChangesAsync(online, CancellationToken.None));
        }

        await using var winner = new PaymentsDbContext(Options());
        await using var loser = new PaymentsDbContext(Options());
        var winnersCash = ACashPaymentFor(orderId, LiqPayAttemptReference.DeskRef(OrderRef, 0));
        var losersCash = ACashPaymentFor(orderId, LiqPayAttemptReference.DeskRef(OrderRef, 0));
        await new PaymentRepository(winner).AddAsync(winnersCash, CancellationToken.None);
        await new PaymentRepository(loser).AddAsync(losersCash, CancellationToken.None);

        Assert.True(await new PaymentRepository(winner).TrySaveChangesAsync(winnersCash, CancellationToken.None));
        Assert.False(await new PaymentRepository(loser).TrySaveChangesAsync(losersCash, CancellationToken.None));

        await using var next = new PaymentsDbContext(Options());
        var nextCash = ACashPaymentFor(orderId, LiqPayAttemptReference.DeskRef(OrderRef, 1));
        await new PaymentRepository(next).AddAsync(nextCash, CancellationToken.None);
        Assert.True(await new PaymentRepository(next).TrySaveChangesAsync(nextCash, CancellationToken.None));

        await using var reader = new PaymentsDbContext(Options());
        Assert.Equal(3, await reader.Payments.CountAsync(p => p.TenantId == Tenant));
    }

    private static Payment ACashPaymentFor(OrderId orderId, string providerOrderRef) =>
        Payment.Create(
            Tenant, orderId, PaymentClientId.ForCrmClient(Guid.NewGuid()), providerOrderRef,
            5000, "Хатха-йога", SettlementKind.Cash);

    // #12364 — two retries of an expired checkout through each online rail's real handler. The order's subject lock
    // (#9172) holds the second back until the first has committed, so it reads a live attempt and is refused. Each
    // retry mints a random reference, so uq_payments_tenant_order_id would accept both: only the lock stands here.
    [Theory]
    [InlineData(PaymentProvider.LiqPay)]
    [InlineData(PaymentProvider.Monobank)]
    public async Task TwoConcurrentRetries_OpenOnePayableCheckout_AndTheOtherIsRefused(PaymentProvider rail)
    {
        var orderId = await AnOrderAsync();
        await using (var seed = new PaymentsDbContext(Options()))
        {
            var abandoned = APaymentFor(orderId, OrderRef);
            abandoned.Expire(abandoned.CreatedAt);
            seed.Payments.Add(abandoned);
            await seed.SaveChangesAsync();
        }

        var outcomes = await Task.WhenAll(RetryAsync(rail, new SlowSave()), RetryAsync(rail, new SlowSave()));

        Assert.Equal(["opened", DomainErrorCodes.Payment.OrderIdExists], outcomes.Order(StringComparer.Ordinal));
        await using var reader = new PaymentsDbContext(Options());
        Assert.Equal(1, await reader.Payments.CountAsync(p => p.TenantId == Tenant && p.Status == PaymentStatus.Pending));
    }

    private async Task<string> RetryAsync(PaymentProvider rail, SaveChangesInterceptor slow)
    {
        await using var ctx = new PaymentsDbContext(new DbContextOptionsBuilder<PaymentsDbContext>(Options()).AddInterceptors(slow).Options);
        var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
        credentials.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
            .Returns(new ResolvedProviderCredential("private", false, "public"));
        var orders = new OrderProvisioner(new OrderRepository(ctx));
        var payer = PaymentClientId.ForCrmClient(Guid.NewGuid());
        try
        {
            if (rail == PaymentProvider.LiqPay)
            {
                await new GenerateLiqPayCheckoutHandler(
                    new PaymentRepository(ctx), orders, Substitute.For<ILiqPaySignatureService>(), credentials,
                    Substitute.For<IProEntitlementQuery>(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance)
                    .HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), payer,
                        OrderRef, 10000, "Хатха-йога", "https://cb", "https://ret"), CancellationToken.None);
            }
            else
            {
                var bank = Substitute.For<IMonobankApiClient>();
                bank.CreateInvoiceAsync(default, default!, default!, default!, default!, default!, default, default, default)
                    .ReturnsForAnyArgs(($"inv-{Guid.NewGuid():N}", "https://page"));
                await new CreateMonobankInvoiceHandler(
                    new PaymentRepository(ctx), orders, bank, credentials,
                    Substitute.For<IPaymentProviderConnectionRepository>(), Substitute.For<IProEntitlementQuery>())
                    .HandleAsync(new CreateMonobankInvoiceCommand(Tenant, payer, OrderRef, 10000, "Хатха-йога",
                        "https://wh", "https://ret"), CancellationToken.None);
            }

            return "opened";
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
    }

    // Holds a save open long enough for the other request to arrive, so the two overlap.
    private sealed class SlowSave : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            return result;
        }
    }

    // A losing attempt must leave NOTHING behind on its context. Payment.Create raises PaymentCreated, and
    // the outbox interceptor drains that during SaveChanges — so the failed commit leaves rows describing
    // a payment that does not exist, and the next commit on the same scope would publish them. This is the
    // assertion that the detach actually happened, and it fails if the catch merely returns false.
    [Fact]
    public async Task ALosingAttempt_LeavesNothingTrackedForTheNextCommit()
    {
        var orderId = await AnOrderAsync();

        await using (var winner = new PaymentsDbContext(Options()))
        {
            var first = APaymentFor(orderId, OrderRef);
            await new PaymentRepository(winner).AddAsync(first, CancellationToken.None);
            await new PaymentRepository(winner).TrySaveChangesAsync(first, CancellationToken.None);
        }

        // Counted AFTER the winner, so the claim is a delta: whatever the fixture and the winning commit
        // legitimately put in the log, the losing attempt must add nothing to it. An absolute number here
        // would be asserting on how many events the setup happens to raise, which is not the claim and
        // breaks the moment an aggregate gains one.
        var logBefore = await OutboxRowCountAsync();

        await using var loser = new PaymentsDbContext(Options());
        var repository = new PaymentRepository(loser);
        var second = APaymentFor(orderId, OrderRef);
        await repository.AddAsync(second, CancellationToken.None);

        Assert.False(await repository.TrySaveChangesAsync(second, CancellationToken.None));

        Assert.DoesNotContain(loser.ChangeTracker.Entries(), e => e.State == EntityState.Added);

        // No PaymentCreated for a payment that does not exist. And it must not have gone DOWN either —
        // the winner's event is in there, so a catch that cleared the log wholesale would fail here too.
        Assert.Equal(logBefore, await OutboxRowCountAsync());

        // And a further commit on that context writes nothing, which is the consequence actually felt: a
        // second payment row, or an event published for a payment that never existed.
        await loser.SaveChangesAsync();

        Assert.Equal(logBefore, await OutboxRowCountAsync());

        await using var reader = new PaymentsDbContext(Options());
        Assert.Single(await reader.Payments.Where(p => p.TenantId == Tenant).ToListAsync());
    }
}
