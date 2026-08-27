using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakeStoredPaymentMethodRepository : IStoredPaymentMethodRepository
{
    private readonly List<StoredPaymentMethod> _store = [];

    public Task<StoredPaymentMethod?> FindAsync(StoredPaymentMethodId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(m => m.Id == id && m.TenantId == tenantId));

    public Task<StoredPaymentMethod?> FindActiveByTokenHashAsync(
        TenantId tenantId, PaymentClientId clientId, PaymentProvider provider, string tokenHash, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(m =>
            m.TenantId == tenantId && m.ClientId == clientId && m.Provider == provider
            && m.TokenHash == tokenHash && m.Status == StoredPaymentMethodStatus.Active));

    public Task<IReadOnlyList<StoredPaymentMethod>> GetByClientAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<StoredPaymentMethod>>(
            _store.Where(m => m.TenantId == tenantId && m.ClientId == clientId).ToList());

    public Task<bool> TryAddAsync(StoredPaymentMethod method, CancellationToken ct)
    {
        // Mirrors the DB's filtered unique index (active token) in-memory, for the race test.
        var isDuplicate = _store.Any(existing =>
            existing.TenantId == method.TenantId && existing.ClientId == method.ClientId
            && existing.Provider == method.Provider && existing.TokenHash == method.TokenHash
            && existing.Status == StoredPaymentMethodStatus.Active && existing.Id != method.Id);
        if (isDuplicate) return Task.FromResult(false);
        _store.Add(method);
        return Task.FromResult(true);
    }
    public Task<bool> HasActiveMethodAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult(_store.Any(m => m.TenantId == tenantId && m.ClientId == clientId && m.Status == StoredPaymentMethodStatus.Active));
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeCredentialEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, ConnectionOwner owner) => "enc:" + plaintext;
    public string Decrypt(string ciphertext, ConnectionOwner owner) => ciphertext["enc:".Length..];
}

file sealed class FakeProviderTokenHasher : IProviderTokenHasher
{
    public string Hash(string token) => "hash:" + token;
}

public sealed class StoredPaymentMethodHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly MaskedCardDisplay Display = new("Visa", "1902", null, null);

    private static SaveStoredPaymentMethodCommand SaveCmd(string token = "token-1", PaymentClientId? client = null) =>
        new(Tenant, client ?? Client, PaymentProvider.Monobank, new ProviderToken(token), Display);

    private static SaveStoredPaymentMethodHandler Handler(IStoredPaymentMethodRepository repo) =>
        new(repo, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());

    [Fact]
    public async Task Save_NewToken_CreatesActiveMethod()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var dto = await Handler(repo).HandleAsync(SaveCmd(), CancellationToken.None);

        Assert.Equal("Active", dto.Status);
        Assert.Equal(Client.Value, dto.ClientId);
    }

    [Fact]
    public async Task Save_SameTokenTwice_IsIdempotent_ReturnsSameMethod()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var handler = Handler(repo);

        var first = await handler.HandleAsync(SaveCmd(), CancellationToken.None);
        var second = await handler.HandleAsync(SaveCmd(), CancellationToken.None);

        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public async Task Save_SameTokenDifferentClient_CreatesSeparateMethod()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var handler = Handler(repo);
        var otherClient = PaymentClientId.ForCrmClient(Guid.NewGuid());

        var first = await handler.HandleAsync(SaveCmd(), CancellationToken.None);
        var second = await handler.HandleAsync(SaveCmd(client: otherClient), CancellationToken.None);

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public async Task GetByClient_ReturnsOnlyMatchingTenantAndClient()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var handler = Handler(repo);
        var otherTenant = TenantId.New();
        var otherClient = PaymentClientId.ForCrmClient(Guid.NewGuid());

        await handler.HandleAsync(SaveCmd("token-a"), CancellationToken.None);
        await handler.HandleAsync(SaveCmd("token-b", otherClient), CancellationToken.None);
        await handler.HandleAsync(new SaveStoredPaymentMethodCommand(otherTenant, Client, PaymentProvider.Monobank, new ProviderToken("token-c"), Display), CancellationToken.None);

        var result = await new GetStoredPaymentMethodsByClientQueryHandler(repo).HandleAsync(
            new GetStoredPaymentMethodsByClientQuery(Tenant, Client), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(Client.Value, result[0].ClientId);
    }

    [Fact]
    public async Task HasActiveMethod_ActiveExists_ReturnsTrue()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        await Handler(repo).HandleAsync(SaveCmd(), CancellationToken.None);

        var result = await new GetHasActiveStoredPaymentMethodQueryHandler(repo).HandleAsync(
            new GetHasActiveStoredPaymentMethodQuery(Tenant, Client), CancellationToken.None);

        Assert.True(result);
    }

    [Fact]
    public async Task HasActiveMethod_OnlyRevokedExists_ReturnsFalse()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var saved = await Handler(repo).HandleAsync(SaveCmd(), CancellationToken.None);
        await new RevokeStoredPaymentMethodHandler(repo).HandleAsync(
            new RevokeStoredPaymentMethodCommand(new StoredPaymentMethodId(saved.Id), Tenant, Client), CancellationToken.None);

        var result = await new GetHasActiveStoredPaymentMethodQueryHandler(repo).HandleAsync(
            new GetHasActiveStoredPaymentMethodQuery(Tenant, Client), CancellationToken.None);

        Assert.False(result);
    }

    [Fact]
    public async Task HasActiveMethod_NoneExist_ReturnsFalse()
    {
        var repo = new FakeStoredPaymentMethodRepository();

        var result = await new GetHasActiveStoredPaymentMethodQueryHandler(repo).HandleAsync(
            new GetHasActiveStoredPaymentMethodQuery(Tenant, Client), CancellationToken.None);

        Assert.False(result);
    }

    [Fact]
    public async Task Revoke_ExistingMethod_TransitionsToRevoked()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var saved = await Handler(repo).HandleAsync(SaveCmd(), CancellationToken.None);

        await new RevokeStoredPaymentMethodHandler(repo).HandleAsync(
            new RevokeStoredPaymentMethodCommand(new StoredPaymentMethodId(saved.Id), Tenant, Client), CancellationToken.None);

        var result = await new GetStoredPaymentMethodsByClientQueryHandler(repo).HandleAsync(
            new GetStoredPaymentMethodsByClientQuery(Tenant, Client), CancellationToken.None);

        Assert.Equal("Revoked", result.Single().Status);
    }

    [Fact]
    public async Task Revoke_NotFound_Throws()
    {
        var repo = new FakeStoredPaymentMethodRepository();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RevokeStoredPaymentMethodHandler(repo).HandleAsync(
                new RevokeStoredPaymentMethodCommand(StoredPaymentMethodId.New(), Tenant, Client), CancellationToken.None));
    }

    [Fact]
    public async Task Revoke_WrongTenant_Throws()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var saved = await Handler(repo).HandleAsync(SaveCmd(), CancellationToken.None);
        var otherTenant = TenantId.New();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RevokeStoredPaymentMethodHandler(repo).HandleAsync(
                new RevokeStoredPaymentMethodCommand(new StoredPaymentMethodId(saved.Id), otherTenant, Client), CancellationToken.None));
    }

    [Fact]
    public async Task Revoke_WrongClient_SameTenant_Throws()
    {
        // INV-PAY-005 — a caller in the same tenant must not be able to revoke another client's
        // stored method just by knowing/guessing its id.
        var repo = new FakeStoredPaymentMethodRepository();
        var saved = await Handler(repo).HandleAsync(SaveCmd(), CancellationToken.None);
        var otherClient = PaymentClientId.ForCrmClient(Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RevokeStoredPaymentMethodHandler(repo).HandleAsync(
                new RevokeStoredPaymentMethodCommand(new StoredPaymentMethodId(saved.Id), Tenant, otherClient), CancellationToken.None));

        var result = await new GetStoredPaymentMethodsByClientQueryHandler(repo).HandleAsync(
            new GetStoredPaymentMethodsByClientQuery(Tenant, Client), CancellationToken.None);
        Assert.Equal("Active", result.Single().Status);
    }

    [Fact]
    public void StoredPaymentMethodDto_HasNoProviderTokenField()
    {
        // INV-PAY-006 — enforced by reflection, not by convention alone.
        var properties = typeof(StoredPaymentMethodDto).GetProperties().Select(p => p.Name);
        Assert.DoesNotContain(properties, name => name.Contains("Token", StringComparison.OrdinalIgnoreCase));
    }
}
