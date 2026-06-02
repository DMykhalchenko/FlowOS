using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record GetClientAchievementsQuery(TenantId TenantId, AchievementClientId ClientId);

public sealed class GetClientAchievementsQueryHandler
{
    private readonly IAchievementRepository _repository;
    public GetClientAchievementsQueryHandler(IAchievementRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<AchievementDto>> HandleAsync(GetClientAchievementsQuery query, CancellationToken cancellationToken)
    {
        var achievements = await _repository.GetByClientAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        return achievements.Select(AchievementDto.From).ToList();
    }
}
