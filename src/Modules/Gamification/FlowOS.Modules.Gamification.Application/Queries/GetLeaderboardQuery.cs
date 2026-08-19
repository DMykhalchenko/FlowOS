// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record GetLeaderboardQuery(TenantId TenantId, int TopN);

public sealed class GetLeaderboardQueryHandler
{
    private const int DefaultTopN = 10;
    private const int MaxTopN = 100;

    private readonly IPointTransactionRepository _repository;
    public GetLeaderboardQueryHandler(IPointTransactionRepository repository) => _repository = repository;

    public Task<IReadOnlyList<LeaderboardEntryDto>> HandleAsync(GetLeaderboardQuery query, CancellationToken cancellationToken)
    {
        var topN = query.TopN <= 0 ? DefaultTopN : Math.Min(query.TopN, MaxTopN);
        return _repository.GetLeaderboardAsync(query.TenantId, topN, cancellationToken);
    }
}
