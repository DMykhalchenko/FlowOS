using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentProviderConnectionOwnerIsolationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_conn_isolation_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task GetByOwner_ReturnsOnlyOwnOwnersConnections()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant1 = TenantId.New();
        var tenant2 = TenantId.New();
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var c1 = PaymentProviderConnection.Connect(ConnectionOwner.Studio(tenant1), PaymentProvider.Monobank, new ProviderCredential("cipher1"), null, userId, now);
            var c2 = PaymentProviderConnection.Connect(ConnectionOwner.Studio(tenant2), PaymentProvider.LiqPay, new ProviderCredential("cipher2"), null, userId, now);
            await repo.AddAsync(c1, CancellationToken.None);
            await repo.AddAsync(c2, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var result = await repo.GetByOwnerAsync(ConnectionOwner.Studio(tenant1), CancellationToken.None);

            Assert.Single(result);
            Assert.Equal(ConnectionOwner.Studio(tenant1), result[0].Owner);
        }
    }

    [Fact]
    public async Task FindAsync_CrossOwnerLookup_ReturnsNull()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var owner = TenantId.New();
        var other = TenantId.New();
        var userId = Guid.NewGuid();

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var connection = PaymentProviderConnection.Connect(ConnectionOwner.Studio(owner), PaymentProvider.Monobank, new ProviderCredential("cipher"), null, userId, DateTimeOffset.UtcNow);
            await repo.AddAsync(connection, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var result = await repo.FindAsync(ConnectionOwner.Studio(other), PaymentProvider.Monobank, CancellationToken.None);

            Assert.Null(result);
        }
    }

    [Fact]
    public async Task PayoutDestination_RoundTripsThroughRealDatabase()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var userId = Guid.NewGuid();
        var payout = new PayoutDestination("IBAN •• 4821", "ФОП Іванов");

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var connection = PaymentProviderConnection.Connect(ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, new ProviderCredential("cipher"), payout, userId, DateTimeOffset.UtcNow);
            await repo.AddAsync(connection, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var loaded = await repo.FindAsync(ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, CancellationToken.None);

            Assert.Equal("IBAN •• 4821", loaded!.PayoutDestination!.Value.MaskedAccountDisplay);
            Assert.Equal("ФОП Іванов", loaded.PayoutDestination!.Value.RecipientDisplayName);
        }
    }

    // DEC-095/ADR-0019 (#4545) — this file used to end with two TenantScopeGuard tests. That guard takes an
    // ITenantOwned, which this aggregate deliberately no longer is, so those tests could not merely be
    // ported: the BOUNDARY MOVED, and deleting them without replacing them would have quietly dropped a
    // layer of defence while every other test stayed green.
    //
    // What protects these rows now is the repository's owner predicate plus the unique index on
    // (owner_kind, owner_id, provider) — so that is what the tests below exercise, against a real database
    // rather than against an in-memory guard.
    //
    // This is the sharpest case, and it does not exist under tenant-only isolation at all: a TenantId and a
    // PlatformActorId are both Guids sharing one column, so a lookup that compared the value and ignored the
    // KIND would hand one subject the other's credentials. Nothing in the type system catches it once they
    // share a column — the predicate has to.
    [Fact]
    public async Task APractitionerAndAStudioSharingAGuid_DoNotSeeEachOthersConnections()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var shared = Guid.NewGuid();
        var studio = ConnectionOwner.Studio(new TenantId(shared));
        var practitioner = ConnectionOwner.Practitioner(PlatformActorId.From(shared));
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        Assert.Equal(studio.Id, practitioner.Id);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            await repo.AddAsync(PaymentProviderConnection.Connect(
                studio, PaymentProvider.Monobank, new ProviderCredential("studio-cipher"), null, userId, now), CancellationToken.None);
            await repo.AddAsync(PaymentProviderConnection.Connect(
                practitioner, PaymentProvider.Monobank, new ProviderCredential("practitioner-cipher"), null, userId, now), CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);

            var studioRow = await repo.FindAsync(studio, PaymentProvider.Monobank, CancellationToken.None);
            var practitionerRow = await repo.FindAsync(practitioner, PaymentProvider.Monobank, CancellationToken.None);

            Assert.Equal("studio-cipher", studioRow!.CredentialRef.CipherText);
            Assert.Equal("practitioner-cipher", practitionerRow!.CredentialRef.CipherText);
            Assert.Single(await repo.GetByOwnerAsync(studio, CancellationToken.None));
            Assert.Single(await repo.GetByOwnerAsync(practitioner, CancellationToken.None));
        }
    }

    // The cross-row half of INV-PAY-009, now keyed by owner. It is a UNIQUE INDEX created by the migration
    // rather than a model-declared one (EF cannot index complex-property members), which makes it exactly
    // the kind of constraint that can silently fail to exist — so it is asserted against a real database.
    [Fact]
    public async Task ASecondConnectionForTheSameOwnerAndProvider_IsRefusedByTheDatabaseAsAlreadyConnected()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var owner = ConnectionOwner.Studio(TenantId.New());
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            await repo.AddAsync(PaymentProviderConnection.Connect(
                owner, PaymentProvider.Monobank, new ProviderCredential("first"), null, userId, now), CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            await repo.AddAsync(PaymentProviderConnection.Connect(
                owner, PaymentProvider.Monobank, new ProviderCredential("second"), null, userId, now), CancellationToken.None);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => repo.SaveChangesAsync(CancellationToken.None));

            Assert.Equal("payment.provider_already_connected", ex.Message);
            Assert.IsType<DbUpdateException>(ex.InnerException);
        }
    }

    // The control for the test above: the SAME provider under a different owner must be allowed, or the
    // index would be enforcing "one connection per provider, platform-wide" and the test above would pass
    // for the wrong reason.
    [Fact]
    public async Task TheSameProviderUnderADifferentOwner_IsAllowed()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            await repo.AddAsync(PaymentProviderConnection.Connect(
                ConnectionOwner.Studio(TenantId.New()), PaymentProvider.Monobank, new ProviderCredential("a"), null, userId, now), CancellationToken.None);
            await repo.AddAsync(PaymentProviderConnection.Connect(
                ConnectionOwner.Practitioner(PlatformActorId.New()), PaymentProvider.Monobank, new ProviderCredential("b"), null, userId, now), CancellationToken.None);

            await repo.SaveChangesAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void AConnectionWithNoOwner_IsRefusedAtConstruction()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PaymentProviderConnection.Connect(
            default, PaymentProvider.Monobank, new ProviderCredential("cipher"), null, Guid.NewGuid(), DateTimeOffset.UtcNow));

        Assert.Equal("payment.connection_owner_required", ex.Message);
    }
}
