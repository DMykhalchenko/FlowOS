using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

// Thin Web client over the studio-instructor commands/queries (#1414). A studio instructor is a teacher
// without a platform account — just a display name the studio owns. Carries the create path used by the
// §4a create form and, since #3261, the tenant roster read that populates the class form's required
// instructor select.
public interface IStudioInstructorClient
{
    Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, CancellationToken cancellationToken);

    // #3261 — the tenant's roster, for the create/edit class form's required teacher select.
    Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken);
}

public sealed class StudioInstructorClient : IStudioInstructorClient
{
    private readonly CreateStudioInstructorHandler _create;
    private readonly GetStudioInstructorsHandler _list;

    public StudioInstructorClient(CreateStudioInstructorHandler create, GetStudioInstructorsHandler list)
    {
        _create = create;
        _list = list;
    }

    public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreateStudioInstructorCommand(tenantId, displayName), cancellationToken);

    public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _list.HandleAsync(new GetStudioInstructorsQuery(tenantId), cancellationToken);
}
