using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class CountingStoredPaymentMethodRepository(IEnumerable<StoredPaymentMethod> seed) : IStoredPaymentMethodRepository
{
    private readonly List<StoredPaymentMethod> _store = [.. seed];

    public int SaveCalls { get; private set; }

    public Task<StoredPaymentMethod?> FindAsync(StoredPaymentMethodId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(m => m.Id == id && m.TenantId == tenantId));

    public Task<StoredPaymentMethod?> FindActiveByTokenHashAsync(
        TenantId tenantId, PaymentClientId clientId, PaymentProvider provider, string tokenHash, CancellationToken ct)
        => Task.FromResult<StoredPaymentMethod?>(null);

    public Task<IReadOnlyList<StoredPaymentMethod>> GetByClientAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<StoredPaymentMethod>>(
            _store.Where(m => m.TenantId == tenantId && m.ClientId == clientId).ToList());

    public Task<bool> HasActiveMethodAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult(false);

    public Task<bool> TryAddAsync(StoredPaymentMethod method, CancellationToken ct)
    {
        _store.Add(method);
        return Task.FromResult(true);
    }

    public Task SaveChangesAsync(CancellationToken ct)
    {
        SaveCalls++;
        return Task.CompletedTask;
    }
}

// #2369 — erasing a client erases their stored card tokens and nothing else; the rows survive as an audit record.
public sealed class EraseStoredPaymentTokensHandlerTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private static StoredPaymentMethod Method(TenantId tenant, PaymentClientId client, string hash) =>
        StoredPaymentMethod.Save(
            tenant, client, PaymentProvider.Monobank, new ProviderToken($"cipher-{hash}"), hash,
            new MaskedCardDisplay("Visa", "1902", null, null), Now);

    [Fact]
    public async Task ErasesEveryTokenOfTheClient_RevokesThem_AndReportsHowManyHeldOne()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var first = Method(Tenant, client, "h1");
        var second = Method(Tenant, client, "h2");
        var repository = new CountingStoredPaymentMethodRepository([first, second]);

        var erased = await new EraseStoredPaymentTokensHandler(repository)
            .HandleAsync(new EraseStoredPaymentTokensCommand(Tenant, client), CancellationToken.None);

        Assert.Equal(2, erased);
        Assert.All(new[] { first, second }, m =>
        {
            Assert.True(m.IsTokenErased);
            Assert.Equal(StoredPaymentMethodStatus.Revoked, m.Status);
            Assert.Equal("1902", m.Display.Last4);
        });
        Assert.Equal(1, repository.SaveCalls);
    }

    [Fact]
    public async Task LeavesAnotherClientAndAnotherTenantUntouched()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var otherClient = Method(Tenant, PaymentClientId.ForCrmClient(Guid.NewGuid()), "h-other-client");
        var otherTenant = Method(TenantId.New(), client, "h-other-tenant");
        var repository = new CountingStoredPaymentMethodRepository([otherClient, otherTenant]);

        var erased = await new EraseStoredPaymentTokensHandler(repository)
            .HandleAsync(new EraseStoredPaymentTokensCommand(Tenant, client), CancellationToken.None);

        Assert.Equal(0, erased);
        Assert.False(otherClient.IsTokenErased);
        Assert.False(otherTenant.IsTokenErased);
        Assert.Equal(StoredPaymentMethodStatus.Active, otherClient.Status);
        Assert.Equal(StoredPaymentMethodStatus.Active, otherTenant.Status);
    }

    [Fact]
    public async Task ASecondRun_ErasesNothing_AndDoesNotSave()
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var repository = new CountingStoredPaymentMethodRepository([Method(Tenant, client, "h1")]);
        var handler = new EraseStoredPaymentTokensHandler(repository);
        await handler.HandleAsync(new EraseStoredPaymentTokensCommand(Tenant, client), CancellationToken.None);

        var again = await handler.HandleAsync(new EraseStoredPaymentTokensCommand(Tenant, client), CancellationToken.None);

        Assert.Equal(0, again);
        Assert.Equal(1, repository.SaveCalls);
    }

    [Fact]
    public async Task AClientWithNoStoredMethods_ErasesNothing_AndDoesNotSave()
    {
        var repository = new CountingStoredPaymentMethodRepository([]);

        var erased = await new EraseStoredPaymentTokensHandler(repository)
            .HandleAsync(
                new EraseStoredPaymentTokensCommand(Tenant, PaymentClientId.ForCrmClient(Guid.NewGuid())),
                CancellationToken.None);

        Assert.Equal(0, erased);
        Assert.Equal(0, repository.SaveCalls);
    }
}
