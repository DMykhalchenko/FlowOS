// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// The editor's edit-mode load (#5244) — the single-path read the canon spec flagged as missing
// ("no single-path GET endpoint exists yet", docs/ui/pages/admin/learning-paths/spec.md). Resolved as a
// query the Web client calls in-process, not a new HTTP route — see ILearningPathClient.
public sealed record GetLearningPathQuery(PlanOwner Owner, LearningPathId PathId);

public sealed class GetLearningPathQueryHandler
{
    private readonly ILearningPathRepository _repository;
    public GetLearningPathQueryHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<LearningPathDetailDto?> HandleAsync(GetLearningPathQuery query, CancellationToken cancellationToken)
    {
        var path = await _repository.FindAsync(query.PathId, query.Owner, cancellationToken).ConfigureAwait(false);
        return path is null ? null : LearningPathDetailDto.From(path);
    }
}
