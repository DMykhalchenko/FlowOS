// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Leasing;

/// <summary>#7342 — answers Leasing's <see cref="IStudioHallDirectory"/> from Scheduling's halls. In the Web layer because Leasing must not
/// reference Scheduling.</summary>
public sealed class StudioHallDirectory : IStudioHallDirectory
{
    private readonly IHallRepository _halls;

    public StudioHallDirectory(IHallRepository halls) => _halls = halls;

    public async Task<IReadOnlyList<Guid>> ListHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
        => [.. (await _halls.GetByTenantAsync(landlordTenantId, cancellationToken).ConfigureAwait(false))
            .OrderBy(h => h.CreatedAtUtc).ThenBy(h => h.Name, StringComparer.Ordinal).ThenBy(h => h.Id.Value)
            .Select(h => h.Id.Value)];
}
