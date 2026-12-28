// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Memberships;

/// <summary>How a class of the usage list ended for the membership (D52-M6): <c>Planned</c> is booked and not yet held, <c>Attended</c> drew a visit because the person came, <c>MissedCharged</c> drew one because a late cancel is charged.</summary>
public enum MembershipUsageState
{
    Planned = 0,
    Attended = 1,
    MissedCharged = 2,
}

public sealed record MembershipUsageRow(Guid SlotId, string Title, DateTimeOffset StartsAt, string? Leader, string? Hall, MembershipUsageState State, string? Member = null);

/// <summary>The two groups of the membership sheet (D52-M6, #9907): «Заплановано» soonest first, «Використано» the newest first; <c>Total</c> is the visits of the plan (taken + left), null for an unlimited membership, whose caption counts «K занять».</summary>
public sealed record MembershipUsage(IReadOnlyList<MembershipUsageRow> Planned, IReadOnlyList<MembershipUsageRow> Used, int? Total);

public interface IMembershipUsageClient
{
    /// <summary>Null when the membership is not of this tenant: a studio never reads another studio's history.</summary>
    Task<MembershipUsage?> GetAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken);
}

// One DI scope per read (ADR-0014): the sheet shares a circuit with every other component on the page. The class of a drawn visit comes from the Attendance side (the consumed
// visit's id is the sealed roster part's id) or, for a late cancel that is charged, from the booking itself (its id is the consumed id); neither is stored on the visit.
internal sealed class MembershipUsageClient(IServiceScopeFactory scopeFactory, TimeProvider clock) : IMembershipUsageClient
{
    public async Task<MembershipUsage?> GetAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var membership = await sp.GetRequiredService<IMembershipRepository>()
            .FindAsync(new MembershipId(membershipId), tenantId, cancellationToken).ConfigureAwait(false);
        if (membership is null)
            return null;

        var bookings = sp.GetRequiredService<IBookingRepository>();
        var occurrences = sp.GetRequiredService<IActOccurrenceRepository>();

        var consumedIds = membership.ConsumedVisits.Select(c => c.AttendanceId).ToList();
        // A shared membership has one row per person per class (DEC-451); a personal one keys by the class alone.
        static Guid? ClientOf(FlowOS.Modules.Booking.Domain.Entities.Booking booking) => booking.Subject.Kind == BookingSubjectKind.Client ? booking.Subject.Id : null;
        Guid? Who(Guid? client) => membership.IsShared ? client ?? membership.ClientId.Value : null;
        var states = new Dictionary<(Guid Slot, Guid? Member), MembershipUsageState>();

        foreach (var visit in membership.ConsumedVisits)
        {
            var occurrence = await occurrences.FindByPartAsync(new ParticipantPartId(visit.AttendanceId), tenantId, cancellationToken).ConfigureAwait(false);
            if (occurrence is not null)
                states[(occurrence.SlotId.Value, Who(visit.MemberClientId))] = MembershipUsageState.Attended;
        }

        var consumedBookings = consumedIds.Count == 0
            ? []
            : await bookings.GetByIdsAsync([.. consumedIds.Select(id => new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(id))], cancellationToken).ConfigureAwait(false);
        foreach (var booking in consumedBookings.Where(b => b.MembershipId == membershipId))
            states.TryAdd((booking.SlotId.Value, Who(ClientOf(booking))), MembershipUsageState.MissedCharged);

        var now = clock.GetUtcNow();
        var planned = (await bookings.GetByMembershipAsync(tenantId, membershipId, cancellationToken).ConfigureAwait(false))
            .Where(b => b.Status == BookingStatus.Confirmed && !states.ContainsKey((b.SlotId.Value, Who(ClientOf(b)))))
            .Select(b => (Slot: b.SlotId.Value, Member: Who(ClientOf(b))))
            .Distinct()
            .ToList();

        var details = sp.GetRequiredService<GetEventDetailHandler>();
        var plannedRows = new List<MembershipUsageRow>();
        var names = new Dictionary<Guid, string?>();
        async Task<string?> FirstNameAsync(Guid? member)
        {
            if (member is not { } id)
                return null;
            if (!names.TryGetValue(id, out var name))
                names[id] = name = (await sp.GetRequiredService<IClientRepository>().FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(id), tenantId, cancellationToken).ConfigureAwait(false))?.FirstName;
            return name;
        }

        foreach (var (slotId, member) in planned)
            if (await RowAsync(details, slotId, MembershipUsageState.Planned, tenantId, cancellationToken).ConfigureAwait(false) is { } row && row.StartsAt > now)
                plannedRows.Add(row with { Member = await FirstNameAsync(member).ConfigureAwait(false) });

        var usedRows = new List<MembershipUsageRow>();
        foreach (var ((slotId, member), state) in states)
            if (await RowAsync(details, slotId, state, tenantId, cancellationToken).ConfigureAwait(false) is { } row)
                usedRows.Add(row with { Member = await FirstNameAsync(member).ConfigureAwait(false) });

        return new MembershipUsage(
            [.. plannedRows.OrderBy(r => r.StartsAt)],
            [.. usedRows.OrderByDescending(r => r.StartsAt)],
            membership.IsUnlimited ? null : membership.RemainingVisits + membership.ConsumedVisits.Count);
    }

    private static async Task<MembershipUsageRow?> RowAsync(GetEventDetailHandler details, Guid slotId, MembershipUsageState state, TenantId tenantId, CancellationToken cancellationToken)
    {
        var detail = await details.HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        return detail is null || detail.TenantId != tenantId.Value
            ? null
            : new MembershipUsageRow(slotId, detail.Title, detail.StartUtc, string.IsNullOrWhiteSpace(detail.InstructorDisplayName) ? null : detail.InstructorDisplayName, detail.HallName, state);
    }
}
