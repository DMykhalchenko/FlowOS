using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

public sealed class SearchClientsQueryTests
{
    [Fact]
    public async Task ReturnsOnlyTenantClients()
    {
        var tenant = TenantId.New();
        var repo = new FakeClientRepository();
        await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(tenant, "Ana", "Koval", "ana@example.com", null, GdprConsentGiven: true), CancellationToken.None);
        await new CreateClientHandler(repo).HandleAsync(
            new CreateClientCommand(TenantId.New(), "Other", "Tenant", "other@example.com", null, GdprConsentGiven: true), CancellationToken.None);

        var result = await new SearchClientsQueryHandler(repo).HandleAsync(
            new SearchClientsQuery(tenant, null, PageRequest.Of(1, 20)), CancellationToken.None);

        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal("ana@example.com", result.Items[0].Email);
    }
}
