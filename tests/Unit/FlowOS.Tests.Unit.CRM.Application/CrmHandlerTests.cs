using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

file sealed class FakeClientRepository : IClientRepository
{
    private readonly List<Client> _store = [];
    public Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.Id == id && c.TenantId == tenantId));
    public Task AddAsync(Client client, CancellationToken ct) { _store.Add(client); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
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
}
