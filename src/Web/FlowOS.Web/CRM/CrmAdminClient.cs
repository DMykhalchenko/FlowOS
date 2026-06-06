using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Web.CRM;

public interface ICrmAdminClient
{
    Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken);
    Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken);
    Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken);
    Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
}

public sealed class CrmAdminClient : ICrmAdminClient
{
    private readonly SearchClientsQueryHandler _search;
    private readonly GetClientQueryHandler _get;
    private readonly CreateClientHandler _create;
    private readonly UpdateClientProfileHandler _update;
    private readonly InactivateClientHandler _inactivate;

    public CrmAdminClient(
        SearchClientsQueryHandler search,
        GetClientQueryHandler get,
        CreateClientHandler create,
        UpdateClientProfileHandler update,
        InactivateClientHandler inactivate)
    {
        _search = search;
        _get = get;
        _create = create;
        _update = update;
        _inactivate = inactivate;
    }

    public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
        => _search.HandleAsync(new SearchClientsQuery(tenantId, searchTerm, PageRequest.Of(page, pageSize)), cancellationToken);

    public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => _get.HandleAsync(new GetClientQuery(tenantId, new ClientId(clientId)), cancellationToken);

    public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreateClientCommand(tenantId, firstName, lastName, email, phone, GdprConsentGiven: true), cancellationToken);

    public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
        => _update.HandleAsync(new UpdateClientProfileCommand(tenantId, new ClientId(clientId), firstName, lastName, email, phone), cancellationToken);

    public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => _inactivate.HandleAsync(new InactivateClientCommand(tenantId, new ClientId(clientId)), cancellationToken);
}
