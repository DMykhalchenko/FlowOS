// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Attendance.Application.Queries;

// DEC-278 / D27-T3 — the studio of a class is read at display by its occurrence reference, because the
// teacher-client chain row carries no tenant (INV-REL-003, INV-REL-005). Cross-tenant by design: the caller
// holds opaque references from its own chain, and gets back only which tenant each belongs to — never the
// occurrence. An occurrence with no studio (an independent teacher's class) is absent from the result.
public sealed record GetOccurrenceTenantsQuery(IReadOnlyCollection<Guid> OccurrenceIds);

public sealed class GetOccurrenceTenantsQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetOccurrenceTenantsQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<Guid, TenantId>> HandleAsync(GetOccurrenceTenantsQuery query, CancellationToken cancellationToken)
        => _repository.FindTenantsOfAsync(query.OccurrenceIds, cancellationToken);
}
