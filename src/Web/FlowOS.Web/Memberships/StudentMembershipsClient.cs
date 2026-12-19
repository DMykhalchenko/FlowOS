// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Memberships;

/// <summary>
/// D52-X44 (#11629) — one of the student's own memberships, in the space that issued it. <see cref="IsCurrent"/>, <see cref="IsExpiring"/> and <see cref="HasLapsed"/> are the aggregate's answers for the studio's day
/// (not «Active» in the status column: expiry is derived from <see cref="ValidUntil"/>, never stored, and a reader must not recompute it, #8655); <see cref="IsFinished"/> is a term that is over or a count that is spent.
/// </summary>
public sealed record StudentMembershipView(
    Guid MembershipId,
    Guid TenantId,
    string SpaceName,
    string PlanName,
    int RemainingVisits,
    int TotalVisits,
    bool IsUnlimited,
    string Status,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    bool IsCurrent,
    bool IsExpiring,
    bool HasLapsed,
    bool NotStarted,
    bool IsPaused,
    bool IsFinished,
    // D52-X45 (#6274): where a student goes to use what the membership entitles to — the space's public schedule (/s/{slug}/classes).
    string SpaceSlug = "",
    // D52-X98 (#12978): the areas the plan covers, shown as «Діє на» in the detail panel.
    PlanScope Scope = PlanScopes.Default,
    // #13219 — the teacher of a teacher's membership; null for a space's.
    Guid? TeacherId = null,
    // The plan it was bought from, to buy it again; null when it was issued by hand, and for a teacher's (a teacher sells their own).
    Guid? PlanId = null);

/// <summary>One class a visit was written off for.</summary>
public sealed record MembershipVisitView(DateTimeOffset StartUtc, string Title);

/// <summary>The purchase of a membership: the day and the price it was sold for.</summary>
public sealed record MembershipPurchaseView(DateTimeOffset At, long PriceKopecks);

/// <summary>D52-X44 (#13219) — what the detail of one membership shows beyond its row: the classes it was spent on (newest first) and what it cost, when that is recorded.</summary>
public sealed record StudentMembershipDetail(IReadOnlyList<MembershipVisitView> Visits, MembershipPurchaseView? Purchase)
{
    public static StudentMembershipDetail Empty { get; } = new([], null);
}

/// <summary>D52-X44 (#13219) — what a booked class says about the membership it is booked on: the visits left after it, and the term.</summary>
public sealed record BookedMembershipView(int LeftAfter, int Total, DateTimeOffset ValidUntil);

/// <summary>D52-X44 (#13219) — the memberships to remind about in «Потребує дії»: those about to end, unless the same plan was already bought again in that space.</summary>
public static class MembershipEnding
{
    public static IReadOnlyList<StudentMembershipView> Of(IReadOnlyList<StudentMembershipView> rows) =>
        [.. rows.Where(r => r.IsExpiring && !rows.Any(other => other.MembershipId != r.MembershipId && r.PlanId is not null && other.PlanId == r.PlanId
            && other.TenantId == r.TenantId && !other.IsFinished && !other.IsExpiring))];
}

public interface IStudentMembershipsClient
{
    /// <summary>Every membership the person holds in any space, found through the CRM clients linked to their account. The ones that can be used today first.</summary>
    Task<IReadOnlyList<StudentMembershipView>> GetMineAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>The detail of one of the person's own memberships; empty for one that is not theirs.</summary>
    Task<StudentMembershipDetail> GetDetailAsync(PlatformActorId actorId, Guid membershipId, CancellationToken cancellationToken);

    /// <summary>For one of the person's own bookings of a class; null when it was not booked on a membership of theirs with counted visits.</summary>
    Task<BookedMembershipView?> GetBookedAsync(PlatformActorId actorId, Guid bookingId, Guid? tenantId, DateTimeOffset classStartUtc, CancellationToken cancellationToken);
}

// Resolved per operation from a fresh DI child scope (ADR-0014): the screens load this beside other components on one circuit, and overlapping reads must not share a DbContext.
public sealed class StudentMembershipsClient : IStudentMembershipsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StudentMembershipsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<StudentMembershipView>> GetMineAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var today = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);
        var inSpaces = await OfSpacesAsync(sp, actorId, today, cancellationToken).ConfigureAwait(false);
        var fromTeachers = await OfTeachersAsync(sp, actorId, today, cancellationToken).ConfigureAwait(false);
        if (fromTeachers.Count == 0)
            return inSpaces;

        // The page's order over both sources: usable today (ends soonest first), then not yet usable, then the finished (latest first).
        var all = inSpaces.Concat(fromTeachers).ToList();
        return
        [
            .. all.Where(r => !r.IsFinished && r.IsCurrent).OrderBy(r => r.ValidUntil).ThenBy(r => r.MembershipId),
            .. all.Where(r => !r.IsFinished && !r.IsCurrent).OrderBy(r => r.ValidFrom).ThenBy(r => r.MembershipId),
            .. all.Where(r => r.IsFinished).OrderByDescending(r => r.ValidUntil).ThenBy(r => r.MembershipId),
        ];
    }

    public async Task<StudentMembershipDetail> GetDetailAsync(PlatformActorId actorId, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var id = new MembershipId(membershipId);

        // A teacher's membership is held by the person: it is found among their own, so another person's id answers nothing.
        var held = await sp.GetRequiredService<ITeacherMembershipRepository>().GetHeldByAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (held.FirstOrDefault(m => m.Id == id) is { } teachers)
        {
            var sale = (await sp.GetRequiredService<ITeacherMembershipRepository>().GetSalesInvolvingAsync(actorId, cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(s => s.MembershipId == id && s.StudentId == actorId);
            return new StudentMembershipDetail(
                await VisitsAsync(sp, teachers.ConsumedVisits, cancellationToken).ConfigureAwait(false),
                sale is { PriceKopecks: > 0 } ? new MembershipPurchaseView(sale.SoldAt, sale.PriceKopecks) : null);
        }

        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        var repository = sp.GetRequiredService<IMembershipRepository>();
        foreach (var client in clients)
        {
            // The membership is asked for in the space of each of the person's own client cards, and only one held by that card is theirs.
            var membership = await repository.FindAsync(id, client.TenantId, cancellationToken).ConfigureAwait(false);
            if (membership is null || membership.ClientId.Value != client.Id.Value)
                continue;

            var price = await sp.GetRequiredService<IMembershipPurchaseRepository>()
                .FindSalePriceKopecksAsync(client.TenantId, id, cancellationToken).ConfigureAwait(false);
            return new StudentMembershipDetail(
                await VisitsAsync(sp, membership.ConsumedVisits, cancellationToken).ConfigureAwait(false),
                price is > 0 ? new MembershipPurchaseView(membership.PurchasedAt, price.Value) : null);
        }

        return StudentMembershipDetail.Empty;
    }

    public async Task<BookedMembershipView?> GetBookedAsync(PlatformActorId actorId, Guid bookingId, Guid? tenantId, DateTimeOffset classStartUtc, CancellationToken cancellationToken)
    {
        var rows = await GetMineAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var ofActor = await bookings.FindByActorSubjectAsync(actorId, cancellationToken).ConfigureAwait(false);
        var booking = tenantId is { } space
            ? await bookings.FindAsync(new BookingId(bookingId), new TenantId(space), cancellationToken).ConfigureAwait(false)
            : ofActor.FirstOrDefault(b => b.Id.Value == bookingId);

        // Only a membership that is among the person's own is told about, whatever the booking points at.
        var membershipId = booking?.MembershipId ?? booking?.TeacherMembershipId;
        var row = rows.FirstOrDefault(r => r.MembershipId == membershipId);
        if (row is null || row.IsUnlimited)
            return null;

        // A visit is written off after the class, so «after this one» also leaves out the earlier classes still ahead that are booked on the same membership.
        var onIt = booking!.MembershipId is not null && tenantId is { } tenant
            ? await bookings.GetByMembershipAsync(new TenantId(tenant), row.MembershipId, cancellationToken).ConfigureAwait(false)
            : ofActor.Where(b => b.TeacherMembershipId == row.MembershipId).ToList();
        var slotIds = onIt.Where(b => b.Status != BookingStatus.Cancelled && b.Id.Value != bookingId).Select(b => b.SlotId.Value).Distinct().ToList();
        var earlier = await CountAheadAsync(sp, slotIds, classStartUtc, cancellationToken).ConfigureAwait(false);

        return new BookedMembershipView(Math.Max(0, row.RemainingVisits - earlier - 1), row.TotalVisits, row.ValidUntil);
    }

    private static async Task<int> CountAheadAsync(IServiceProvider sp, IReadOnlyList<Guid> slotIds, DateTimeOffset classStartUtc, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return 0;

        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var origins = await sp.GetRequiredService<ISlotOriginReader>().GetOriginsAsync(slotIds, cancellationToken).ConfigureAwait(false);
        var ahead = 0;
        foreach (var space in origins.Where(o => o.Value.TenantId is not null).GroupBy(o => o.Value.TenantId!.Value))
        {
            var slots = await sp.GetRequiredService<GetSlotsByIdsQueryHandler>()
                .HandleAsync(new GetSlotsByIdsQuery(new TenantId(space.Key), [.. space.Select(o => o.Key)]), cancellationToken).ConfigureAwait(false);
            ahead += slots.Count(s => s.StartUtc > now && s.StartUtc < classStartUtc);
        }

        return ahead;
    }

    // A visit is an attendance id; its class is read through the occurrence it belongs to, in whichever space that class was held. A visit whose class cannot be read is left out of the list.
    private static async Task<IReadOnlyList<MembershipVisitView>> VisitsAsync(IServiceProvider sp, IReadOnlyCollection<ConsumedVisit> consumed, CancellationToken cancellationToken)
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
            visits.AddRange(slots.Select(s => new MembershipVisitView(s.StartUtc, string.IsNullOrWhiteSpace(s.Title) ? s.Discipline ?? string.Empty : s.Title)));
        }

        return [.. visits.OrderByDescending(v => v.StartUtc)];
    }

    private static async Task<IReadOnlyList<StudentMembershipView>> OfSpacesAsync(IServiceProvider sp, PlatformActorId actorId, DateOnly today, CancellationToken cancellationToken)
    {
        // A person is a separate CRM client in every space they belong to (#3961), so «mine» is a set of ids, and only the person's own are ever asked for.
        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (clients.Count == 0)
            return [];

        var rows = await sp.GetRequiredService<GetMembershipsOfClientsQueryHandler>()
            .HandleAsync(new GetMembershipsOfClientsQuery(actorId, [.. clients.Select(c => new MembershipClientId(c.Id.Value))], today), cancellationToken)
            .ConfigureAwait(false);
        if (rows.Count == 0)
            return [];

        var tenants = sp.GetRequiredService<ITenantRepository>();
        var spaces = new Dictionary<Guid, (string Name, string Slug)>();
        var result = new List<StudentMembershipView>(rows.Count);
        foreach (var row in rows)
        {
            if (!spaces.TryGetValue(row.TenantId, out var space))
            {
                var tenant = await tenants.FindAsync(new TenantId(row.TenantId), cancellationToken).ConfigureAwait(false);
                space = (tenant?.Name ?? string.Empty, tenant?.Slug ?? string.Empty);
                spaces[row.TenantId] = space;
            }

            var m = row.Membership;
            result.Add(new StudentMembershipView(
                m.Id, row.TenantId, space.Name, m.PlanName, m.RemainingVisits, row.TotalVisits, m.IsUnlimited, m.Status, m.ValidFrom, m.ValidUntil,
                m.IsValidToday == true, row.IsEnding, m.HasLapsed == true, row.NotStarted, row.IsPaused, row.IsFinished, space.Slug, m.Scope, PlanId: row.SourcePlanId));
        }

        return result;
    }

    // #12916 — a teacher's membership is held by the person, not by a space's client: the teacher's name stands where the space's does, and there is no space to open.
    private static async Task<IReadOnlyList<StudentMembershipView>> OfTeachersAsync(IServiceProvider sp, PlatformActorId actorId, DateOnly today, CancellationToken cancellationToken)
    {
        var held = await sp.GetRequiredService<GetTeacherMembershipsHeldQueryHandler>()
            .HandleAsync(new GetTeacherMembershipsHeldQuery(actorId, today), cancellationToken).ConfigureAwait(false);
        if (held.Count == 0)
            return [];

        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var names = new Dictionary<PlatformActorId, string>();
        var result = new List<StudentMembershipView>(held.Count);
        foreach (var m in held)
        {
            if (!names.TryGetValue(m.TeacherId, out var name))
            {
                name = (await practitioners.GetOwnProfileAsync(m.TeacherId, cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
                names[m.TeacherId] = name;
            }

            result.Add(new StudentMembershipView(
                m.MembershipId, Guid.Empty, name, m.PlanName, m.RemainingVisits, m.TotalVisits, m.IsUnlimited, m.Status, m.ValidFrom, m.ValidUntil,
                m.IsCurrent, m.IsExpiring, m.HasLapsed, m.NotStarted, m.IsPaused, m.IsFinished, string.Empty, m.Scope, m.TeacherId.Value));
        }

        return result;
    }
}
