// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// #6091, DEC-137 §4/§6 — this module's step of the orchestrated account merge: re-point every
// crm.clients row linked to the retired actor id onto the survivor, per tenant, without ever
// violating the one-actor-one-client-per-tenant invariant (uq_clients_tenant_linked_actor).
public sealed class MoveClientLinksOnMergeHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();
    private static readonly TenantId TenantA = TenantId.New();
    private static readonly TenantId TenantB = TenantId.New();

    [Fact]
    public async Task Handle_RetiredAccountHasNoLinkedClients_IsANoOp()
    {
        var repository = new FakeClientLinkRepository();
        var handler = new MoveClientLinksOnMergeHandler(repository);

        await handler.HandleAsync(
            new MoveClientLinksOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.False(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task Handle_AChildOfTheRetiredAccount_IsTheSurvivorsChild()
    {
        var repository = new FakeClientLinkRepository();
        var child = Client.Create(TenantA, "Марко", string.Empty, gdprConsentGiven: true, lastNameOptional: true, guardian: PlatformActorId.From(RetiredAccountId));
        await repository.AddAsync(child, CancellationToken.None);
        var handler = new MoveClientLinksOnMergeHandler(repository);

        await handler.HandleAsync(new MoveClientLinksOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.Equal(PlatformActorId.From(SurvivorAccountId), child.GuardianActorId);
        Assert.True(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task Handle_OneTenantLinkedToRetired_MovesItToTheSurvivor()
    {
        var repository = new FakeClientLinkRepository();
        var client = LinkedClient(TenantA, RetiredAccountId);
        await repository.AddAsync(client, CancellationToken.None);
        var handler = new MoveClientLinksOnMergeHandler(repository);

        await handler.HandleAsync(
            new MoveClientLinksOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        var moved = await repository.FindByLinkedActorAsync(TenantA, PlatformActorId.From(SurvivorAccountId), CancellationToken.None);
        Assert.NotNull(moved);
        Assert.Equal(client.Id, moved!.Id);
        Assert.Null(await repository.FindByLinkedActorAsync(TenantA, PlatformActorId.From(RetiredAccountId), CancellationToken.None));
        Assert.True(repository.SaveChangesCalled);
    }

    // DEC-137 §4: "the retired actor may be linked from more than one tenant's CRM" — every tenant
    // re-points independently.
    [Fact]
    public async Task Handle_RetiredLinkedAcrossMultipleTenants_MovesEachOne()
    {
        var repository = new FakeClientLinkRepository();
        var clientA = LinkedClient(TenantA, RetiredAccountId);
        var clientB = LinkedClient(TenantB, RetiredAccountId);
        await repository.AddAsync(clientA, CancellationToken.None);
        await repository.AddAsync(clientB, CancellationToken.None);
        var handler = new MoveClientLinksOnMergeHandler(repository);

        await handler.HandleAsync(
            new MoveClientLinksOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        var survivorActorId = PlatformActorId.From(SurvivorAccountId);
        Assert.NotNull(await repository.FindByLinkedActorAsync(TenantA, survivorActorId, CancellationToken.None));
        Assert.NotNull(await repository.FindByLinkedActorAsync(TenantB, survivorActorId, CancellationToken.None));
    }

    [Fact]
    public async Task Handle_SurvivorAlreadyLinkedInThatTenant_IsANoOp_NoDuplicateNoError()
    {
        var repository = new FakeClientLinkRepository();
        var client = LinkedClient(TenantA, SurvivorAccountId);
        await repository.AddAsync(client, CancellationToken.None);
        var handler = new MoveClientLinksOnMergeHandler(repository);

        await handler.HandleAsync(
            new MoveClientLinksOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.False(repository.SaveChangesCalled);
        var survivorClient = await repository.FindByLinkedActorAsync(
            TenantA, PlatformActorId.From(SurvivorAccountId), CancellationToken.None);
        Assert.Equal(client.Id, survivorClient!.Id);
    }

    // Both accounts hold a DIFFERENT client row in the same tenant — re-pointing would violate the
    // per-tenant unique index. Refuse that tenant rather than crash on the constraint or silently
    // pick a winner; a tenant with no conflict still moves.
    [Fact]
    public async Task Handle_BothAccountsLinkedInSameTenant_ReportsAConflict_NeverPicksAWinner()
    {
        var repository = new FakeClientLinkRepository();
        var survivorClient = LinkedClient(TenantA, SurvivorAccountId);
        var retiredClient = LinkedClient(TenantA, RetiredAccountId);
        await repository.AddAsync(survivorClient, CancellationToken.None);
        await repository.AddAsync(retiredClient, CancellationToken.None);
        var handler = new MoveClientLinksOnMergeHandler(repository);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new MoveClientLinksOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None));

        Assert.Equal("crm.client_link_conflict_on_merge", ex.Message);
        Assert.False(repository.SaveChangesCalled);
        Assert.Equal(retiredClient.Id,
            (await repository.FindByLinkedActorAsync(TenantA, PlatformActorId.From(RetiredAccountId), CancellationToken.None))!.Id);
    }

    // A conflicting tenant must not block progress elsewhere: the non-conflicting tenant still moves
    // and is saved, even though the handler goes on to throw for the conflicting one.
    [Fact]
    public async Task Handle_OneTenantConflicts_AnotherStillMoves()
    {
        var repository = new FakeClientLinkRepository();
        var survivorClientA = LinkedClient(TenantA, SurvivorAccountId);
        var retiredClientA = LinkedClient(TenantA, RetiredAccountId);
        var retiredClientB = LinkedClient(TenantB, RetiredAccountId);
        await repository.AddAsync(survivorClientA, CancellationToken.None);
        await repository.AddAsync(retiredClientA, CancellationToken.None);
        await repository.AddAsync(retiredClientB, CancellationToken.None);
        var handler = new MoveClientLinksOnMergeHandler(repository);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new MoveClientLinksOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None));

        Assert.NotNull(await repository.FindByLinkedActorAsync(
            TenantB, PlatformActorId.From(SurvivorAccountId), CancellationToken.None));
        Assert.True(repository.SaveChangesCalled);
    }

    // DEC-137 §6: safe to run twice. A moved tenant no longer matches the retired-actor query, so a
    // redelivery re-tries only what is still unresolved — here, nothing.
    [Fact]
    public async Task Handle_CalledTwice_IsIdempotent()
    {
        var repository = new FakeClientLinkRepository();
        var client = LinkedClient(TenantA, RetiredAccountId);
        await repository.AddAsync(client, CancellationToken.None);
        var handler = new MoveClientLinksOnMergeHandler(repository);
        var command = new MoveClientLinksOnMergeCommand(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        var moved = await repository.FindByLinkedActorAsync(TenantA, PlatformActorId.From(SurvivorAccountId), CancellationToken.None);
        Assert.NotNull(moved);
        Assert.Equal(client.Id, moved!.Id);
    }

    private static Client LinkedClient(TenantId tenant, Guid actorId) =>
        Client.CreateLinked(tenant, PlatformActorId.From(actorId), email: null, displayName: "Test Client", phone: "+380501234567");

    private sealed class FakeClientLinkRepository : IClientRepository
    {
        private readonly List<Client> _store = [];
        public bool SaveChangesCalled { get; private set; }

        public Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c => c.Id == id && c.TenantId == tenantId));

        public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.LinkedActorId == actorId));

        public Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Client>>([.. _store.Where(c => c.GuardianActorId == guardian && !c.IsErased)]);

        public Task<IReadOnlyList<Client>> GetByLinkedActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Client>>(_store.Where(c => c.LinkedActorId == actorId).ToList());

        public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Email == email));

        public Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string rawPhone, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Client>>(_store.Where(c => c.TenantId == tenantId && c.Phone == rawPhone).ToList());

        public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Client>>(_store.Where(c => c.TenantId == tenantId).Skip(skip).Take(take).ToList());

        public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ClientId> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Client>>(_store.Where(c => c.TenantId == tenantId && ids.Contains(c.Id)).ToList());

        public Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Client>>(_store
                .Where(c => c.TenantId == tenantId && c.RelationshipStartedAt >= from && c.RelationshipStartedAt <= to)
                .ToList());

        public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken cancellationToken) =>
            Task.FromResult(_store.Count(c => c.TenantId == tenantId));

        public Task AddAsync(Client client, CancellationToken cancellationToken)
        {
            _store.Add(client);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCalled = true;
            return Task.CompletedTask;
        }
    }
}
