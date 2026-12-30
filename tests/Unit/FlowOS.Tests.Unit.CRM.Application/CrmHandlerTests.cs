using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

internal sealed class FakeClientRepository : IClientRepository
{
    private readonly List<Client> _store = [];

    public Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.Id == id && c.TenantId == tenantId));

    public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.LinkedActorId == actorId));

    public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Email == email));

    public Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string normalizedPhone, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Client>>(_store
            .Where(c => c.TenantId == tenantId && !c.IsErased && c.Phone == normalizedPhone)
            .ToList());

    // #2540 — the «Клієнти» cell's read: who JOINED in this window, newest first.
    public Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Client>>(_store
            .Where(c => c.TenantId == tenantId && c.RelationshipStartedAt >= from && c.RelationshipStartedAt <= to)
            .OrderByDescending(c => c.RelationshipStartedAt)
            .ToList());

    public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken ct)
    {
        var q = _store.Where(c => c.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim().ToLowerInvariant();
            q = q.Where(c =>
                c.FirstName.ToLower().Contains(term) ||
                c.LastName.ToLower().Contains(term) ||
                (c.Email != null && c.Email.Contains(term)));
        }

        return Task.FromResult<IReadOnlyList<Client>>(q.Skip(skip).Take(take).ToList());
    }

    public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ClientId> ids, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Client>>(
            _store.Where(c => c.TenantId == tenantId && ids.Contains(c.Id)).ToList());

    public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken ct)
    {
        var q = _store.Where(c => c.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim().ToLowerInvariant();
            q = q.Where(c =>
                c.FirstName.ToLower().Contains(term) ||
                c.LastName.ToLower().Contains(term) ||
                (c.Email != null && c.Email.Contains(term)));
        }

        return Task.FromResult(q.Count());
    }

    public Task AddAsync(Client client, CancellationToken ct) { _store.Add(client); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

    public Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public Task<IReadOnlyList<Client>> GetByLinkedActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Client>>([]);
}

public sealed class CrmHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task CreateClient_ValidInput_ReturnsActiveClientDto()
    {
        var repo = new FakeClientRepository();
        var dto = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        Assert.Equal("Active", dto.Status);
        Assert.Equal("ana@example.com", dto.Email);
    }

    [Fact]
    public async Task CreateClient_EmptyFirstName_Throws()
    {
        var repo = new FakeClientRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateClientHandler(repo).HandleAsync(
                new CreateClientCommand(Tenant, "", "Koval", "a@b.com", null, GdprConsentGiven: true), CancellationToken.None));
    }

    [Fact]
    public async Task CreateClient_EmailNormalisedToLowercase()
    {
        var repo = new FakeClientRepository();
        var dto = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ANA@EXAMPLE.COM", null, GdprConsentGiven: true), CancellationToken.None);

        Assert.Equal("ana@example.com", dto.Email);
    }

    [Fact]
    public async Task InactivateClient_ActiveClient_ReturnsInactiveDto()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var dto = await new InactivateClientHandler(repo).HandleAsync(
            new InactivateClientCommand(Tenant, new ClientId(created.Id)), CancellationToken.None);

        Assert.Equal("Inactive", dto.Status);
    }

    [Fact]
    public async Task InactivateClient_NotFound_Throws()
    {
        var repo = new FakeClientRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new InactivateClientHandler(repo).HandleAsync(
                new InactivateClientCommand(Tenant, ClientId.New()), CancellationToken.None));
    }

    [Fact]
    public async Task ReactivateClient_InactiveClient_ReturnsActiveDto()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);
        await new InactivateClientHandler(repo).HandleAsync(
            new InactivateClientCommand(Tenant, new ClientId(created.Id)), CancellationToken.None);

        var dto = await new ReactivateClientHandler(repo).HandleAsync(
            new ReactivateClientCommand(Tenant, new ClientId(created.Id)), CancellationToken.None);

        Assert.Equal("Active", dto.Status);
    }

    [Fact]
    public async Task ReactivateClient_NotFound_Throws()
    {
        var repo = new FakeClientRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ReactivateClientHandler(repo).HandleAsync(
                new ReactivateClientCommand(Tenant, ClientId.New()), CancellationToken.None));
    }

    [Fact]
    public async Task BlockThenUnblockClient_RoundTripsStatus()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var blocked = await new BlockClientHandler(repo).HandleAsync(
            new BlockClientCommand(Tenant, new ClientId(created.Id)), CancellationToken.None);
        var unblocked = await new UnblockClientHandler(repo).HandleAsync(
            new UnblockClientCommand(Tenant, new ClientId(created.Id)), CancellationToken.None);

        Assert.Equal("Blocked", blocked.Status);
        Assert.Equal("Active", unblocked.Status);
    }

    [Fact]
    public async Task BlockClient_OtherTenant_Throws()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new BlockClientHandler(repo).HandleAsync(
                new BlockClientCommand(TenantId.New(), new ClientId(created.Id)), CancellationToken.None));

        Assert.Equal("crm.client_not_found", ex.Message);
    }

    [Fact]
    public async Task UnblockClient_OtherTenant_Throws()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);
        await new BlockClientHandler(repo).HandleAsync(
            new BlockClientCommand(Tenant, new ClientId(created.Id)), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UnblockClientHandler(repo).HandleAsync(
                new UnblockClientCommand(TenantId.New(), new ClientId(created.Id)), CancellationToken.None));
    }

    [Fact]
    public async Task GetClient_ExistingClient_ReturnsDto()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var dto = await new GetClientQueryHandler(repo).HandleAsync(
            new GetClientQuery(Tenant, new ClientId(created.Id)), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(created.Id, dto!.Id);
    }

    [Fact]
    public async Task GetClient_WrongTenant_ReturnsNull()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var dto = await new GetClientQueryHandler(repo).HandleAsync(
            new GetClientQuery(TenantId.New(), new ClientId(created.Id)), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task UpdateProfile_ChangesContactDetails()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var dto = await new UpdateClientProfileHandler(repo).HandleAsync(
            new UpdateClientProfileCommand(Tenant, new ClientId(created.Id), "Olena", "Koval", "Olena@example.com", "+380501234567"), CancellationToken.None);

        Assert.Equal("Olena", dto.FirstName);
        Assert.Equal("olena@example.com", dto.Email);
        Assert.Equal("+380501234567", dto.Phone);
    }

    [Fact]
    public async Task UpdateProfile_NotFound_Throws()
    {
        var repo = new FakeClientRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateClientProfileHandler(repo).HandleAsync(
                new UpdateClientProfileCommand(Tenant, ClientId.New(), "A", "B", "a@b.com", null), CancellationToken.None));
    }

    [Fact]
    public async Task SearchClients_ReturnsOnlyTenantClients()
    {
        var repo = new FakeClientRepository();
        await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);
        await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(TenantId.New(), "Other", "Tenant", "other@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var result = await new SearchClientsQueryHandler(repo).HandleAsync(
            new SearchClientsQuery(Tenant, null, FlowOS.BuildingBlocks.Application.Pagination.PageRequest.Of(1, 20)), CancellationToken.None);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal("ana@example.com", result.Items[0].Email);
    }

    [Fact]
    public async Task SearchClients_FiltersBySearchTerm()
    {
        var repo = new FakeClientRepository();
        await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);
        await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Bohdan", "Melnyk", "bohdan@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var result = await new SearchClientsQueryHandler(repo).HandleAsync(
            new SearchClientsQuery(Tenant, "ana", FlowOS.BuildingBlocks.Application.Pagination.PageRequest.Of(1, 20)), CancellationToken.None);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal("ana@example.com", result.Items[0].Email);
    }

    [Fact]
    public async Task SetClientNote_SetsAndReturnsNote()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var dto = await new SetClientNoteHandler(repo).HandleAsync(
            new SetClientNoteCommand(Tenant, new ClientId(created.Id), "Переважає ранки"), CancellationToken.None);

        Assert.Equal("Переважає ранки", dto.PrivateNote);
    }

    [Fact]
    public async Task SetClientNote_BlankNote_ClearsNote()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        await new SetClientNoteHandler(repo).HandleAsync(
            new SetClientNoteCommand(Tenant, new ClientId(created.Id), "note"), CancellationToken.None);
        var dto = await new SetClientNoteHandler(repo).HandleAsync(
            new SetClientNoteCommand(Tenant, new ClientId(created.Id), "   "), CancellationToken.None);

        Assert.Null(dto.PrivateNote);
    }

    [Fact]
    public async Task SetClientNote_ErasedClient_Throws()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        await new EraseClientDataHandler(repo, FixedTimeProvider.At20260115).HandleAsync(
            new EraseClientDataCommand(Tenant, new ClientId(created.Id)), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetClientNoteHandler(repo).HandleAsync(
                new SetClientNoteCommand(Tenant, new ClientId(created.Id), "note"), CancellationToken.None));
    }

    [Fact]
    public async Task ClientDto_IncludesPrivateNote()
    {
        var repo = new FakeClientRepository();
        var created = await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(Tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        await new SetClientNoteHandler(repo).HandleAsync(
            new SetClientNoteCommand(Tenant, new ClientId(created.Id), "VIP"), CancellationToken.None);

        var dto = await new GetClientQueryHandler(repo).HandleAsync(
            new GetClientQuery(Tenant, new ClientId(created.Id)), CancellationToken.None);

        Assert.Equal("VIP", dto!.PrivateNote);
    }
}
