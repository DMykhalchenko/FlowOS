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
// `Series` makes `StartsUtc` a single anchor that the handler expands the way CreateSlotSeriesHandler does, in the schedule's zone, so a caller that only knows the
// shape of a series (the wizard before it is saved) asks about the same weeks the save will count.
public sealed record GetOnlineWeekQuotaQuery(
    TenantId? TenantId,
    PlatformActorId? ActorId,
    IReadOnlyCollection<DateTimeOffset> StartsUtc,
    ScheduleSlotId? ExcludeSlotId = null,
    OnlineWeekSeries? Series = null);

public sealed record OnlineWeekSeries(RecurrenceFrequency Frequency, int? OccurrenceCount, DateTimeOffset? UntilUtc);

// `Used` is the owner's online classes already held in the checked week (D23-R1: the tariff screen draws it as «0 з 1»); 0 when the owner has no limit, because nothing is counted then.
public sealed record OnlineWeekQuotaDto(int? Limit, bool IsFree, DateTimeOffset WeekFromUtc, DateTimeOffset WeekToUtc, DateOnly WeekStart, int Used = 0);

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

        var zone = _zone?.Zone ?? TimeZoneInfo.Utc;
        var starts = query.Series is { } series ? CreateSlotSeriesHandler.StartsOf(query.StartsUtc.Min(), series.Frequency, series.OccurrenceCount, series.UntilUtc, _zone?.Zone) : query.StartsUtc;
        // A series that expands to nothing (a count below one, an until-date before the first class) has no week to ask about; the save refuses it too.
        if (starts.Count == 0)
            throw new InvalidOperationException("schedule.slot_time_required");

        var reading = await OnlineClassQuota
            .ReadAsync(_quota, _slots, zone, query.TenantId, query.ActorId, starts, cancellationToken, query.ExcludeSlotId)
            .ConfigureAwait(false);

        if (reading.Limit is null)
            return new OnlineWeekQuotaDto(null, true, default, default, default);

        var taken = reading.FirstTaken;
        var week = taken ?? reading.Weeks[0];
        // The Monday of the week in the SAME zone the week was cut in, so a caller never converts it with a zone of its own.
        var weekStart = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(week.From, zone).DateTime);
        return new OnlineWeekQuotaDto(reading.Limit, taken is null, week.From, week.To, weekStart, week.Existing);
    }
}
