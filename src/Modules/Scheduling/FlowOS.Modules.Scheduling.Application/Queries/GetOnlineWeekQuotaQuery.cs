// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// D17-Q2…Q5 / D18-C8 (DEC-231, DEC-236) — «is the week free» for the indicator «Ліміт» on the step «Де». The starts are the classes about to be created: one for a
// single class, every start of a series. The answer is the first TAKEN week when there is one (a series shows the first taken week, D17-Q5), otherwise the
// first week. `Limit` null means the owner has no limit (Pro): the indicator is not shown then.
public sealed record GetOnlineWeekQuotaQuery(
    TenantId? TenantId,
    PlatformActorId? ActorId,
    IReadOnlyCollection<DateTimeOffset> StartsUtc,
    ScheduleSlotId? ExcludeSlotId = null);

public sealed record OnlineWeekQuotaDto(int? Limit, bool IsFree, DateTimeOffset WeekFromUtc, DateTimeOffset WeekToUtc, DateOnly WeekStart);

public sealed class GetOnlineWeekQuotaHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IPlanQuotaQuery? _quota;
    private readonly IScheduleTimeZone? _zone;

    public GetOnlineWeekQuotaHandler(IScheduleSlotRepository slots, IPlanQuotaQuery? quota = null, IScheduleTimeZone? zone = null)
    {
        _slots = slots;
        _quota = quota;
        _zone = zone;
    }

    public async Task<OnlineWeekQuotaDto> HandleAsync(GetOnlineWeekQuotaQuery query, CancellationToken cancellationToken)
    {
        if (query.StartsUtc.Count == 0)
            throw new InvalidOperationException("schedule.slot_time_required");

        var reading = await OnlineClassQuota
            .ReadAsync(_quota, _slots, _zone?.Zone ?? TimeZoneInfo.Utc, query.TenantId, query.ActorId, query.StartsUtc, cancellationToken, query.ExcludeSlotId)
            .ConfigureAwait(false);

        if (reading.Limit is null)
            return new OnlineWeekQuotaDto(null, true, default, default, default);

        var taken = reading.FirstTaken;
        var week = taken ?? reading.Weeks[0];
        // The Monday of the week in the SAME zone the week was cut in, so a caller never converts it with a zone of its own.
        var weekStart = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(week.From, _zone?.Zone ?? TimeZoneInfo.Utc).DateTime);
        return new OnlineWeekQuotaDto(reading.Limit, taken is null, week.From, week.To, weekStart);
    }
}
