// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// #7373 / D17-Q2…Q4 (DEC-231) — what the indicator «Ліміт» on the step «Де» and the dock key «Активувати Pro» read. `Limit` null is a subject with no limit (Pro):
// nothing is shown and «Далі» stays. `WeekStart` is the Monday of the checked week in the owner's zone, so the component draws weeks without knowing a zone.
public sealed record OnlineWeekQuota(int? Limit, bool IsFree, DateOnly WeekStart)
{
    public bool IsLimited => Limit is not null;

    // D17-Q4: a taken week turns «Далі» into «Активувати Pro»; a free week, a Pro owner and an offline class leave it.
    public bool BlocksNext => IsLimited && !IsFree;
}

public interface IOnlineWeekQuotaClient
{
    // One start for a single class, every start of a series: the answer is the first taken week (D17-Q5).
    Task<OnlineWeekQuota> GetAsync(
        TenantId? tenantId, PlatformActorId? actorId, IReadOnlyCollection<DateTimeOffset> startsUtc, CancellationToken cancellationToken);
}

// ADR-0014: every operation resolves its handler from a fresh DI child scope.
public sealed class OnlineWeekQuotaClient : IOnlineWeekQuotaClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly StudioTime _time;

    public OnlineWeekQuotaClient(IServiceScopeFactory scopeFactory, StudioTime time)
    {
        _scopeFactory = scopeFactory;
        _time = time;
    }

    public async Task<OnlineWeekQuota> GetAsync(
        TenantId? tenantId, PlatformActorId? actorId, IReadOnlyCollection<DateTimeOffset> startsUtc, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var answer = await scope.ServiceProvider.GetRequiredService<GetOnlineWeekQuotaHandler>()
            .HandleAsync(new GetOnlineWeekQuotaQuery(tenantId, actorId, startsUtc), cancellationToken).ConfigureAwait(false);

        var weekStart = answer.Limit is null ? default : DateOnly.FromDateTime(_time.ToDisplay(answer.WeekFromUtc).DateTime);
        return new OnlineWeekQuota(answer.Limit, answer.IsFree, weekStart);
    }
}
