using Microsoft.Extensions.DependencyInjection;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #2364/DEC-067 — StudentPaymentMethodsClient is the sole caller path for the «Оплата» list + revoke.
// The revoke handler scopes only by (id, tenant), so the caller-owns-it guard lives in this client:
// a student may see and revoke only their own linked client's cards, never another client's in the
// same tenant. These tests pin that boundary and the Active-only list projection.
public sealed class StudentPaymentMethodsClientTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MaskedCardDisplay Display = new("Visa", "4242", null, null);

    [Fact]
    public async Task GetStoredMethods_ReturnsOnlyActive_ForTheLinkedClient()
    {
        var actorId = Guid.NewGuid();
        var repo = new FakeStoredPaymentMethodRepository();
        var caller = Link(actorId, out var callerClientId);

        repo.Seed(Method(callerClientId, "tok-active"));
        var revoked = Method(callerClientId, "tok-revoked");
        revoked.Revoke(DateTimeOffset.UtcNow);
        repo.Seed(revoked);

        var client = ClientFor(repo, caller);
        var methods = await client.GetStoredMethodsAsync(Tenant.Value, actorId, CancellationToken.None);

        Assert.Single(methods);
        Assert.Equal("Active", methods[0].Status);
    }

    [Fact]
    public async Task GetStoredMethods_NoLinkedClient_ReturnsEmpty()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var client = ClientFor(repo, new FakeClientRepository());

        var methods = await client.GetStoredMethodsAsync(Tenant.Value, Guid.NewGuid(), CancellationToken.None);

        Assert.Empty(methods);
    }

    [Fact]
    public async Task RevokeStoredMethod_OwnMethod_RevokesIt()
    {
        var actorId = Guid.NewGuid();
        var repo = new FakeStoredPaymentMethodRepository();
        var caller = Link(actorId, out var callerClientId);

        var own = Method(callerClientId, "tok-own");
        repo.Seed(own);

        var client = ClientFor(repo, caller);
        var revoked = await client.RevokeStoredMethodAsync(Tenant.Value, actorId, own.Id.Value, CancellationToken.None);

        Assert.True(revoked);
        Assert.Equal(StoredPaymentMethodStatus.Revoked, own.Status);
    }

    [Fact]
    public async Task RevokeStoredMethod_AnotherClientsMethodInSameTenant_DoesNotRevoke()
    {
        var actorId = Guid.NewGuid();
        var repo = new FakeStoredPaymentMethodRepository();
        var caller = Link(actorId, out _);

        // A card belonging to a *different* client in the same tenant.
        var otherClientId = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var foreign = Method(otherClientId, "tok-foreign");
        repo.Seed(foreign);

        var client = ClientFor(repo, caller);
        var revoked = await client.RevokeStoredMethodAsync(Tenant.Value, actorId, foreign.Id.Value, CancellationToken.None);

        Assert.False(revoked);
        Assert.Equal(StoredPaymentMethodStatus.Active, foreign.Status);
    }

    [Fact]
    public async Task RevokeStoredMethod_NoLinkedClient_ReturnsFalse()
    {
        var repo = new FakeStoredPaymentMethodRepository();
        var orphan = Method(PaymentClientId.ForCrmClient(Guid.NewGuid()), "tok-x");
        repo.Seed(orphan);

        var client = ClientFor(repo, new FakeClientRepository());
        var revoked = await client.RevokeStoredMethodAsync(Tenant.Value, Guid.NewGuid(), orphan.Id.Value, CancellationToken.None);

        Assert.False(revoked);
        Assert.Equal(StoredPaymentMethodStatus.Active, orphan.Status);
    }

    private static StoredPaymentMethod Method(PaymentClientId clientId, string token) =>
        StoredPaymentMethod.Save(Tenant, clientId, PaymentProvider.Monobank, new ProviderToken(token), "hash:" + token, Display, DateTimeOffset.UtcNow);

    // #4638 — a client linked to an actor resolves to the ACTOR-kind PaymentClientId (the payer-resolution
    // policy prefers the actor whenever a link exists), not the CRM-kind id the pre-fix code hand-built
    // here. Seeding under the wrong kind is exactly the mismatch that made a paid card invisible in this
    // panel.
    private static FakeClientRepository Link(Guid actorId, out PaymentClientId clientId)
    {
        var linked = Client.CreateLinked(Tenant, new PlatformActorId(actorId), "student@example.com");
        clientId = PaymentClientId.ForPlatformActor(new PlatformActorId(actorId));
        return new FakeClientRepository(linked, new PlatformActorId(actorId));
    }

    // The client resolves its handlers per-operation from a child scope now (ADR-0014, #2583) — so the
    // test hands it a real container rather than the handlers themselves, and thereby exercises the very
    // resolution path production uses. Constructor-injected, these came from the CIRCUIT's scope and the
    // shared DbContext behind them was one overlapping call away from "A second operation was started".
    private static StudentPaymentMethodsClient ClientFor(FakeStoredPaymentMethodRepository repo, FakeClientRepository clients)
    {
        var services = new ServiceCollection();
        services.AddScoped<IStoredPaymentMethodRepository>(_ => repo);
        services.AddScoped<IClientRepository>(_ => clients);
        services.AddScoped<IPaymentPayerResolver, PaymentPayerResolver>();
        services.AddScoped<GetHasActiveStoredPaymentMethodQueryHandler>();
        services.AddScoped<GetStoredPaymentMethodsByClientQueryHandler>();
        services.AddScoped<RevokeStoredPaymentMethodHandler>();

        var provider = services.BuildServiceProvider();
        return new StudentPaymentMethodsClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private sealed class FakeStoredPaymentMethodRepository : IStoredPaymentMethodRepository
    {
        private readonly List<StoredPaymentMethod> _store = [];

        public void Seed(StoredPaymentMethod method) => _store.Add(method);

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

        public Task<bool> HasActiveMethodAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
            => Task.FromResult(_store.Any(m => m.TenantId == tenantId && m.ClientId == clientId && m.Status == StoredPaymentMethodStatus.Active));

        public Task<bool> TryAddAsync(StoredPaymentMethod method, CancellationToken ct)
        {
            _store.Add(method);
            return Task.FromResult(true);
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeClientRepository : IClientRepository
    {
        public Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Client>>([]);

        private readonly Client? _linked;
        private readonly PlatformActorId? _actorId;

        public FakeClientRepository() { }

        public FakeClientRepository(Client linked, PlatformActorId actorId)
        {
            _linked = linked;
            _actorId = actorId;
        }

        public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(_linked is not null && _actorId == actorId ? _linked : null);

        public Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(_linked is not null && _linked.Id == id ? _linked : null);
        public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string normalizedPhone, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ClientId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Client client, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken)
            => throw new NotImplementedException();

        public Task<IReadOnlyList<FlowOS.Modules.CRM.Domain.Aggregates.Client>> GetByLinkedActorAcrossTenantsAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.CRM.Domain.Aggregates.Client>>([]);
    }
}
