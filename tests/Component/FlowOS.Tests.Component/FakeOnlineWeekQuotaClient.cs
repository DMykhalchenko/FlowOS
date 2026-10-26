// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// #7373 — the answer of the weekly online limit for the wizard; the default is a Pro owner (no limit), so a test that is not about the limit sees no indicator.
internal sealed class FakeOnlineWeekQuotaClient(OnlineWeekQuota? answer = null) : IOnlineWeekQuotaClient
{
    public OnlineWeekQuota? Answer { get; set; } = answer;

    public List<(TenantId? Tenant, PlatformActorId? Actor, IReadOnlyCollection<DateTimeOffset> Starts, OnlineWeekSeries? Series)> Calls { get; } = [];

    public Task<OnlineWeekQuota> GetAsync(
        TenantId? tenantId, PlatformActorId? actorId, IReadOnlyCollection<DateTimeOffset> startsUtc, OnlineWeekSeries? series, CancellationToken cancellationToken)
    {
        Calls.Add((tenantId, actorId, startsUtc, series));
        return Task.FromResult(Answer ?? new OnlineWeekQuota(null, true, default));
    }
}
