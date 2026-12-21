// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// ADR-0014: every operation resolves its handler from a fresh DI child scope.
public sealed class OnlineWeekQuotaClient : IOnlineWeekQuotaClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public OnlineWeekQuotaClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<OnlineWeekQuota> GetAsync(
        TenantId? tenantId, PlatformActorId? actorId, IReadOnlyCollection<DateTimeOffset> startsUtc, OnlineWeekSeries? series, CancellationToken cancellationToken)
    {
        // No date chosen yet (or a series that expands to nothing): there is no week to ask about, so there is nothing to show and nothing to block.
        if (startsUtc.Count == 0)
            return new OnlineWeekQuota(null, true, default);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var answer = await scope.ServiceProvider.GetRequiredService<GetOnlineWeekQuotaHandler>()
            .HandleAsync(new GetOnlineWeekQuotaQuery(tenantId, actorId, startsUtc, Series: series), cancellationToken).ConfigureAwait(false);

        return new OnlineWeekQuota(answer.Limit, answer.IsFree, answer.WeekStart, answer.Used);
    }
}
