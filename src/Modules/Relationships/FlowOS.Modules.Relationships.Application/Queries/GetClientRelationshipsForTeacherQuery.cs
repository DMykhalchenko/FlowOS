// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// DEC-097 — "the relationship" is a DERIVED read over the append-only TeacherClientAct chain, never a
// stored state. INV-REL-003: joins only on TeacherId — no path here accepts a bare TenantId.
public sealed record GetClientRelationshipsForTeacherQuery(PlatformActorId TeacherId, bool IncludeHidden = false);

public sealed class GetClientRelationshipsForTeacherHandler
{
    private readonly ITeacherClientRepository _repository;

    public GetClientRelationshipsForTeacherHandler(ITeacherClientRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ClientRelationshipSummary>> HandleAsync(
        GetClientRelationshipsForTeacherQuery query, CancellationToken cancellationToken)
    {
        var all = await _repository
            .GetClientRelationshipsForTeacherAsync(query.TeacherId, cancellationToken)
            .ConfigureAwait(false);

        return query.IncludeHidden ? all : all.Where(r => !r.Hidden).ToList();
    }
}
