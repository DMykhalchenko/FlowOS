// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

internal static class MembershipVisits
{
    // A visit is an attendance id; its class is read through the occurrence it belongs to, in whichever space that class was held or in none. A visit whose class cannot be read is left out of the list.
    // The ids come from a membership the caller already owns, so reading a class with no space by its id shows nobody else's.
    public static async Task<IReadOnlyList<MembershipVisitView>> ReadAsync(IServiceProvider sp, IReadOnlyCollection<ConsumedVisit> consumed, CancellationToken cancellationToken)
    {
        if (consumed.Count == 0)
            return [];

        var slotOf = await sp.GetRequiredService<GetVisitSlotsQueryHandler>()
            .HandleAsync(new GetVisitSlotsQuery([.. consumed.Select(v => v.AttendanceId)]), cancellationToken).ConfigureAwait(false);
        var origins = await sp.GetRequiredService<ISlotOriginReader>()
            .GetOriginsAsync([.. slotOf.Values.Distinct()], cancellationToken).ConfigureAwait(false);

        var visits = new List<MembershipVisitView>();
        foreach (var space in origins.Where(o => o.Value.TenantId is not null).GroupBy(o => o.Value.TenantId!.Value))
        {
            var slots = await sp.GetRequiredService<GetSlotsByIdsQueryHandler>()
                .HandleAsync(new GetSlotsByIdsQuery(new TenantId(space.Key), [.. space.Select(o => o.Key)]), cancellationToken).ConfigureAwait(false);
            visits.AddRange(slots.Select(s => View(s.StartUtc, s.Title, s.Discipline)));
        }

        foreach (var origin in origins.Where(o => o.Value.TenantId is null))
        {
            if (await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(origin.Key), cancellationToken).ConfigureAwait(false) is { TimeRange: { } time } slot)
                visits.Add(View(time.StartUtc, slot.Title, slot.Discipline));
        }

        return [.. visits.OrderByDescending(v => v.StartUtc)];
    }

    private static MembershipVisitView View(DateTimeOffset startUtc, string title, string? discipline) =>
        new(startUtc, string.IsNullOrWhiteSpace(title) ? discipline ?? string.Empty : title);
}
