// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.LearningPaths;

public interface ILearningPathClient
{
    Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken cancellationToken);

    Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken);
}

// ADR-0014: every operation resolves its handler from its own child scope, so two components on one
// circuit never share the circuit's LearningPathsDbContext.
public sealed class LearningPathClient : ILearningPathClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public LearningPathClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PublishedLearningPathDto?> GetPublishedAsync(
        TenantId tenantId, string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPublishedLearningPathQueryHandler>();
        return await handler.HandleAsync(new GetPublishedLearningPathQuery(tenantId, slug), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
        TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTenantLearningPathsQueryHandler>();
        return await handler.HandleAsync(new GetTenantLearningPathsQuery(tenantId, statusFilter, page), cancellationToken).ConfigureAwait(false);
    }
}
