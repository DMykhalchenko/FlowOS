// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.PlatformAdmin;

/// <param name="FromUtc">Inclusive start of the week the caller drew in the studio's zone.</param>
/// <param name="ToUtc">Exclusive end of it — the next Monday's midnight, the same half-open week the quota itself counts.</param>
public sealed record GetStudioOnlineClassesWeekForOperatorQuery(OperatorContext Operator, Guid StudioId, DateTimeOffset FromUtc, DateTimeOffset ToUtc);

/// <summary>The plan's weekly limit of online classes (null for a space with Pro — none) and how many the space holds that week: two numbers, never a class.</summary>
public sealed record StudioOnlineClassesWeek(int? Limit, int Used);

/// <summary>
/// «онлайн N з M на тиждень» of the operator's studio card (#7555, D34-S2: «ліміти»). The limit is Platform's (<see cref="IPlanQuotaQuery"/>) and the count is
/// Scheduling's own — what the quota itself counts, the owner's non-cancelled online classes by the week of their start (DEC-222) — so the card and the
/// refusal a host meets agree. The count is read even when there is no limit: a space with Pro is shown what it uses under «без ліміту». Writes no audit
/// entry of its own — it is composed into the studio detail, whose opening the Platform module has already recorded.
/// </summary>
public sealed class GetStudioOnlineClassesWeekForOperatorHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IPlanQuotaQuery _quota;

    public GetStudioOnlineClassesWeekForOperatorHandler(IScheduleSlotRepository slots, IPlanQuotaQuery quota)
    {
        _slots = slots;
        _quota = quota;
    }

    public async Task<StudioOnlineClassesWeek> HandleAsync(GetStudioOnlineClassesWeekForOperatorQuery query, CancellationToken cancellationToken)
    {
        var studio = new TenantId(query.StudioId);
        var limit = await _quota.LimitAsync(studio, QuotaKind.OnlineClassesPerWeek, cancellationToken).ConfigureAwait(false);
        var used = await _slots.CountOnlineByOwnerAsync(SlotOwner.Studio(studio), query.FromUtc, query.ToUtc, cancellationToken).ConfigureAwait(false);
        return new StudioOnlineClassesWeek(limit, used);
    }
}
