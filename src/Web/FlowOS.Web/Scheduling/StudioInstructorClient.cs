using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

// Thin Web client over the existing CreateStudioInstructorCommand (#1414). A studio instructor is a
// teacher without a platform account — just a display name the studio owns. No list query exists yet,
// so this client currently carries only the create path used by the §4a create form.
public interface IStudioInstructorClient
{
    Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, CancellationToken cancellationToken);
}

public sealed class StudioInstructorClient : IStudioInstructorClient
{
    private readonly CreateStudioInstructorHandler _create;

    public StudioInstructorClient(CreateStudioInstructorHandler create) => _create = create;

    public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreateStudioInstructorCommand(tenantId, displayName), cancellationToken);
}
