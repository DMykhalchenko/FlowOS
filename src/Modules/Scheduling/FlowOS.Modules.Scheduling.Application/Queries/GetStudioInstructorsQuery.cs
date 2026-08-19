// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #3261 — the tenant's instructor roster for the create/edit class form's required teacher select.
// Tenant-scoped; ordered by display name at the repository.
public sealed record GetStudioInstructorsQuery(TenantId TenantId);

public sealed class GetStudioInstructorsHandler
{
    private readonly IStudioInstructorRepository _instructors;

    public GetStudioInstructorsHandler(IStudioInstructorRepository instructors) => _instructors = instructors;

    public async Task<IReadOnlyList<StudioInstructorDto>> HandleAsync(
        GetStudioInstructorsQuery query, CancellationToken cancellationToken)
    {
        var instructors = await _instructors.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return instructors.Select(StudioInstructorDto.From).ToList();
    }
}
