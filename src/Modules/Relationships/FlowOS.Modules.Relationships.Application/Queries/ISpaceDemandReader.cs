// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Relationships.Application.Queries;

// DEC-270 (#7464). Both reads are aggregates computed by the database — GROUP BY … HAVING count >= AggregateDisclosure.MinimumGroupSize —
// so no list of ids is pulled into memory and no batch cap is needed (Q3).
public interface ISpaceDemandReader
{
    Task<IReadOnlyList<SessionRequestDemandRow>> GetSessionRequestGroupsAsync(
        TenantId space, string timeZoneId, CancellationToken cancellationToken);

    // Students are the space's CRM clients with a linked account (DEC-032) and status Active (Q2).
    Task<IReadOnlyList<DisciplineInterestRow>> GetDisciplineInterestGroupsAsync(TenantId space, CancellationToken cancellationToken);
}
