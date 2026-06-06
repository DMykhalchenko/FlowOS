using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Web.Gamification;

public interface IGamificationAdminClient
{
    Task<PagedResult<AchievementDto>> GetClientAchievementsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken);
}

public sealed class GamificationAdminClient : IGamificationAdminClient
{
    private readonly GetClientAchievementsQueryHandler _getAchievements;

    public GamificationAdminClient(GetClientAchievementsQueryHandler getAchievements)
        => _getAchievements = getAchievements;

    public Task<PagedResult<AchievementDto>> GetClientAchievementsAsync(
        TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
        => _getAchievements.HandleAsync(
            new GetClientAchievementsQuery(tenantId, new AchievementClientId(clientId), PageRequest.Of(page, pageSize)),
            cancellationToken);
}
