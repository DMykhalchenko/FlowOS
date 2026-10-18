// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// The zone the weeks of the online quota are drawn in (D17-Q1, DEC-231: Monday to Sunday in the OWNER's zone). Implemented in Web by the
// studio clock; Scheduling does not know where the zone comes from.
public interface IScheduleTimeZone
{
    TimeZoneInfo Zone { get; }
}

// DEC-222 / #7341 — the online-class quota that replaces the Pro-only gate: a subject without Pro may hold a few online classes a week
// (QuotaKind.OnlineClassesPerWeek), a subject with Pro none-limited. Platform states the LIMIT and counts nothing; Scheduling owns
// what is counted — the owner's non-cancelled online classes by the week of their start — and compares.
internal static class OnlineClassQuota
{
    // One local week the new classes touch: what the owner already holds in it and how many the caller adds.
    internal readonly record struct WeekUse(DateTimeOffset From, DateTimeOffset To, int Existing, int Adding)
    {
        public bool IsOver(int max) => Existing + Adding > max;
    }

    // The limit and, when there is one, every week the new classes touch. `Limit` null is a subject with no limit: nothing is counted then.
    internal readonly record struct Reading(int? Limit, IReadOnlyList<WeekUse> Weeks)
    {
        public WeekUse? FirstTaken
        {
            get
            {
                if (Limit is not { } max)
                    return null;

                foreach (var week in Weeks)
                    if (week.IsOver(max))
                        return week;

                return null;
            }
        }
    }

    // The subject is the slot's OWNER (DEC-094 rules 3/7): the studio when a tenant is named, the practitioner otherwise; never «Pro if either».
    // The ONE read of «is the week free»: the refusal below and the indicator on the step «Де» (D17-Q2, D18-C8) both go through it.
    public static async Task<Reading> ReadAsync(
        IPlanQuotaQuery? quota,
        IScheduleSlotRepository slots,
        TimeZoneInfo zone,
        TenantId? tenantId,
        PlatformActorId? actorId,
        IReadOnlyCollection<DateTimeOffset> startsUtc,
        CancellationToken cancellationToken,
        ScheduleSlotId? excludeSlotId = null)
    {
        var q = quota ?? throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);

        int? limit;
        SlotOwner owner;
        if (tenantId is { } tenant)
        {
            limit = await q.LimitAsync(tenant, QuotaKind.OnlineClassesPerWeek, cancellationToken).ConfigureAwait(false);
            owner = SlotOwner.Studio(tenant);
        }
        else if (actorId is { } actor)
        {
            limit = await q.LimitAsync(actor, QuotaKind.OnlineClassesPerWeek, cancellationToken).ConfigureAwait(false);
            owner = SlotOwner.Practitioner(actor);
        }
        else
        {
            throw new InvalidOperationException("schedule.slot_owner_required");
        }

        if (limit is null)
            return new Reading(null, []);

        var weeks = new List<WeekUse>();
        foreach (var week in startsUtc.GroupBy(start => WeekOf(start, zone)).OrderBy(g => g.Key.From))
        {
            var existing = await slots.CountOnlineByOwnerAsync(owner, week.Key.From, week.Key.To, cancellationToken, excludeSlotId).ConfigureAwait(false);
            weeks.Add(new WeekUse(week.Key.From, week.Key.To, existing, week.Count()));
        }

        return new Reading(limit, weeks);
    }

    // Every week the new classes touch is checked, so a series is refused when ANY of its weeks would go over, before anything is written.
    public static async Task EnsureWithinAsync(
        IPlanQuotaQuery? quota,
        IScheduleSlotRepository slots,
        TimeZoneInfo zone,
        TenantId? tenantId,
        PlatformActorId? actorId,
        IReadOnlyCollection<DateTimeOffset> startsUtc,
        CancellationToken cancellationToken,
        ScheduleSlotId? excludeSlotId = null)
    {
        var reading = await ReadAsync(quota, slots, zone, tenantId, actorId, startsUtc, cancellationToken, excludeSlotId).ConfigureAwait(false);

        if (reading.FirstTaken is not null)
            throw new InvalidOperationException(DomainErrorCodes.Platform.QuotaExceededOnlineClasses);
    }

    // The local Monday-to-Sunday week of an instant, as [From, To) instants. Local dates do the arithmetic, so a week that holds a clock
    // change is 167 or 169 hours long and still ends where the next Monday begins.
    private static (DateTimeOffset From, DateTimeOffset To) WeekOf(DateTimeOffset instant, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(instant, zone).DateTime.Date;
        var monday = local.AddDays(-(((int)local.DayOfWeek + 6) % 7));
        return (MidnightUtc(monday, zone), MidnightUtc(monday.AddDays(7), zone));
    }

    private static DateTimeOffset MidnightUtc(DateTime localDate, TimeZoneInfo zone)
    {
        var local = localDate;
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(30);

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
