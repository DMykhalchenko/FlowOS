using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #1911 — CollaborationDto now carries TenantName, resolved by CollaborationClient in one
// batch per distinct studio (mirrors StudentClient.GetFeedAsync / FeedSlotMapper), instead of
// CollaborationsPage doing its own per-render N-lookup loop against ITenantRepository.
public sealed class CollaborationClientTests
{
    [Fact]
    public async Task GetOwnCollaborationsAsync_PopulatesTenantName_ResolvingEachDistinctStudioOnce()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var repository = new FakeStudioCollaborationRepository();
        await repository.AddAsync(StudioCollaboration.Invite(tenantA, actorId, new PractitionerProfileId(Guid.NewGuid())), CancellationToken.None);
        await repository.AddAsync(StudioCollaboration.Invite(tenantA, actorId, new PractitionerProfileId(Guid.NewGuid())), CancellationToken.None);
        await repository.AddAsync(StudioCollaboration.Invite(tenantB, actorId, new PractitionerProfileId(Guid.NewGuid())), CancellationToken.None);

        var tenants = new FakeTenantRepository();
        tenants.Seed(tenantA, "Studio A");
        tenants.Seed(tenantB, "Studio B");

        var client = BuildClient(repository, tenants);

        var result = await client.GetOwnCollaborationsAsync(actorId, CancellationToken.None);

        Assert.Equal(3, result.Count);
        Assert.All(result.Where(c => c.TenantId == tenantA.Value), c => Assert.Equal("Studio A", c.TenantName));
        Assert.All(result.Where(c => c.TenantId == tenantB.Value), c => Assert.Equal("Studio B", c.TenantName));
        Assert.Equal(2, tenants.LookupCount); // one per distinct tenant, not one per collaboration
    }

    [Fact]
    public async Task GetOwnCollaborationsAsync_NoCollaborations_SkipsTenantLookupsEntirely()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenants = new FakeTenantRepository();
        var client = BuildClient(new FakeStudioCollaborationRepository(), tenants);

        var result = await client.GetOwnCollaborationsAsync(actorId, CancellationToken.None);

        Assert.Empty(result);
        Assert.Equal(0, tenants.LookupCount);
    }

    // #2184 — gates the Платіжна система/Підписка settings categories.
    [Fact]
    public async Task IsIndependentAsync_NoActiveCollaboration_ReturnsTrue()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var repository = new FakeStudioCollaborationRepository();
        var invited = StudioCollaboration.Invite(tenantId, actorId, new PractitionerProfileId(Guid.NewGuid()));
        await repository.AddAsync(invited, CancellationToken.None);

        var client = BuildClient(repository, new FakeTenantRepository());

        Assert.True(await client.IsIndependentAsync(actorId, CancellationToken.None));
    }

    [Fact]
    public async Task IsIndependentAsync_HasActiveCollaboration_ReturnsFalse()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var repository = new FakeStudioCollaborationRepository();
        var active = StudioCollaboration.Invite(tenantId, actorId, new PractitionerProfileId(Guid.NewGuid()));
        active.Accept();
        await repository.AddAsync(active, CancellationToken.None);

        var client = BuildClient(repository, new FakeTenantRepository());

        Assert.False(await client.IsIndependentAsync(actorId, CancellationToken.None));
    }

    [Fact]
    public async Task IsIndependentAsync_NoCollaborationsAtAll_ReturnsTrue()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var client = BuildClient(new FakeStudioCollaborationRepository(), new FakeTenantRepository());

        Assert.True(await client.IsIndependentAsync(actorId, CancellationToken.None));
    }

    private static CollaborationClient BuildClient(FakeStudioCollaborationRepository repository, FakeTenantRepository tenants) => new(
        new GetCollaborationsByActorHandler(repository),
        new GetIsIndependentPractitionerHandler(repository),
        new InviteCollaborationHandler(repository, new ThrowingPractitionerProfileRepository()),
        new AcceptCollaborationHandler(repository),
        new DeclineCollaborationHandler(repository),
        new WithdrawCollaborationHandler(repository),
        new PauseCollaborationHandler(repository),
        new ResumeCollaborationHandler(repository),
        new EndCollaborationHandler(repository),
        new GrantPorukaHandler(repository),
        tenants);

    private sealed class FakeStudioCollaborationRepository : IStudioCollaborationRepository
    {
        private readonly Dictionary<CollaborationId, StudioCollaboration> _store = [];

        public Task<StudioCollaboration?> FindAsync(CollaborationId id, CancellationToken ct)
        {
            _store.TryGetValue(id, out var c);
            return Task.FromResult(c);
        }

        public Task<IReadOnlyList<StudioCollaboration>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioCollaboration>>(
                _store.Values.Where(c => c.TenantId == tenantId).Skip(skip).Take(take).ToList());

        public Task<IReadOnlyList<StudioCollaboration>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioCollaboration>>(
                _store.Values.Where(c => c.PractitionerActorId == actorId).ToList());

        public Task AddAsync(StudioCollaboration collaboration, CancellationToken ct)
        {
            _store[collaboration.Id] = collaboration;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeTenantRepository : ITenantRepository
    {
        private readonly Dictionary<Guid, string> _names = [];
        public int LookupCount { get; private set; }

        public void Seed(TenantId id, string name) => _names[id.Value] = name;

        public Task<Tenant?> FindAsync(TenantId id, CancellationToken ct)
        {
            LookupCount++;
            return Task.FromResult(_names.TryGetValue(id.Value, out var name) ? Tenant.Create(id, name, name.ToLowerInvariant()) : null);
        }

        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Tenant tenant, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingPractitionerProfileRepository : IPractitionerProfileRepository
    {
        public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindBySlugAsync(string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> SearchAsync(IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(PractitionerProfile profile, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
