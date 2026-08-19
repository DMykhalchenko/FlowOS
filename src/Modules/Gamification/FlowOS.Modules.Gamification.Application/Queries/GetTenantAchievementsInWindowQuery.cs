// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Gamification.Application.Queries;

// The read behind the «Досягнення» feed cell (#2506, epic #2473): every achievement unlocked in the
// tenant within [From, To], newest first — the tenant-wide inverse of GetClientAchievementsQuery, which
// answers "what has THIS client earned?" and needs a client picked before it can answer anything.
public sealed record GetTenantAchievementsInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantAchievementsInWindowQueryHandler
{
    private readonly IAchievementRepository _repository;

    public GetTenantAchievementsInWindowQueryHandler(IAchievementRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<AchievementDto>> HandleAsync(
        GetTenantAchievementsInWindowQuery query, CancellationToken cancellationToken)
    {
        var achievements = await _repository
            .GetUnlockedInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return achievements.Select(AchievementDto.From).ToList();
    }
}
