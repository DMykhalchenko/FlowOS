// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Memberships;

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
            var mine = new MembershipClientId(client.Id.Value);
            if (membership is null || !membership.IsUsedBy(mine))
                continue;

            if (membership.IsShared)
                return await SharedDetailAsync(sp, membership, mine, cancellationToken).ConfigureAwait(false);

            var price = await sp.GetRequiredService<IMembershipPurchaseRepository>()
                .FindSalePriceKopecksAsync(client.TenantId, id, cancellationToken).ConfigureAwait(false);
            return new StudentMembershipDetail(
                await VisitsAsync(sp, membership.ConsumedVisits, cancellationToken).ConfigureAwait(false),
                price is > 0 ? new MembershipPurchaseView(membership.PurchasedAt, price.Value) : null);
        }

        return StudentMembershipDetail.Empty;
    }

    // DEC-451 — the owner reads counts per person (with the last class of their own and of a child); a member reads their own classes and nothing of the others'.
    private static async Task<StudentMembershipDetail> SharedDetailAsync(IServiceProvider sp, Membership membership, MembershipClientId mine, CancellationToken cancellationToken)
    {
        var clients = sp.GetRequiredService<IClientRepository>();
        async Task<string> NameAsync(MembershipClientId id)
        {
            var client = await clients.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(id.Value), membership.TenantId, cancellationToken).ConfigureAwait(false);
            return client is null ? string.Empty : $"{client.FirstName} {client.LastName}".Trim();
        }
        List<ConsumedVisit> Of(MembershipClientId id) =>
            [.. membership.ConsumedVisits.Where(v => (v.MemberClientId ?? membership.ClientId.Value) == id.Value)];

        var owner = mine == membership.ClientId;
        var price = owner
            ? await sp.GetRequiredService<IMembershipPurchaseRepository>().FindSalePriceKopecksAsync(membership.TenantId, membership.Id, cancellationToken).ConfigureAwait(false)
            : null;
        var members = new List<SharedMemberView>();
        if (owner)
        {
            foreach (var (id, isChild) in membership.Members.OrderBy(m => m.AddedAt).Select(m => (m.ClientId, m.IsChild)).Prepend((membership.ClientId, false)))
            {
                var drawn = Of(id);
                var last = id == membership.ClientId || isChild
                    ? (await VisitsAsync(sp, drawn, cancellationToken).ConfigureAwait(false)).FirstOrDefault()
                    : null;
                members.Add(new SharedMemberView(id.Value, await NameAsync(id).ConfigureAwait(false), isChild, id == membership.ClientId, drawn.Count, last));
            }
        }

        return new StudentMembershipDetail(
            owner ? [] : await VisitsAsync(sp, Of(mine), cancellationToken).ConfigureAwait(false),
            price is > 0 ? new MembershipPurchaseView(membership.PurchasedAt, price.Value) : null,
            new SharedMembershipView(owner, membership.Seats, owner ? string.Empty : await NameAsync(membership.ClientId).ConfigureAwait(false), members, membership.AllowsChildren));
    }

    public async Task<string> CreateInviteAsync(PlatformActorId actorId, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var (membership, mine) = await OwnCardAsync(sp, actorId, new MembershipId(membershipId), cancellationToken).ConfigureAwait(false);
        var code = await sp.GetRequiredService<CreateMembershipInviteHandler>()
            .HandleAsync(new CreateMembershipInviteCommand(membership.TenantId, membership.Id, mine, actorId), cancellationToken).ConfigureAwait(false);
        return code.Value;
    }

    public async Task AddChildAsync(PlatformActorId actorId, Guid membershipId, string name, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var (membership, mine) = await OwnCardAsync(sp, actorId, new MembershipId(membershipId), cancellationToken).ConfigureAwait(false);
        if (membership.ClientId != mine)
            throw new InvalidOperationException("membership.not_found");

        membership.EnsureRoomFor(isChild: true);
        var parts = name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var child = await sp.GetRequiredService<CreateClientHandler>()
            .HandleAsync(new CreateClientCommand(membership.TenantId, parts.FirstOrDefault() ?? string.Empty, parts.Length > 1 ? parts[1].Trim() : string.Empty,
                Email: null, Phone: null, GdprConsentGiven: true, LastNameOptional: true, Origin: ClientOrigin.Membership, GuardianActorId: actorId), cancellationToken)
            .ConfigureAwait(false);
        await sp.GetRequiredService<AddMembershipChildHandler>()
            .HandleAsync(new AddMembershipChildCommand(membership.TenantId, membership.Id, new MembershipClientId(child.Id), mine), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task RemoveMemberAsync(PlatformActorId actorId, Guid membershipId, Guid? memberClientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var (membership, mine) = await OwnCardAsync(sp, actorId, new MembershipId(membershipId), cancellationToken).ConfigureAwait(false);
        // #13852 — recorded before the child leaves the membership: afterwards nothing says whose child the card is.
        if (memberClientId is { } child && membership.ClientId == mine && membership.Members.Any(m => m.IsChild && m.ClientId.Value == child))
        {
            var cards = sp.GetRequiredService<IClientRepository>();
            if (await cards.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(child), membership.TenantId, cancellationToken).ConfigureAwait(false) is { } card)
            {
                card.RecordGuardian(actorId);
                await cards.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        await sp.GetRequiredService<RemoveMembershipMemberHandler>()
            .HandleAsync(new RemoveMembershipMemberCommand(membership.TenantId, membership.Id, memberClientId is { } other ? new MembershipClientId(other) : mine, mine), cancellationToken)
            .ConfigureAwait(false);
    }

    // The membership and which of the person's own client cards is on it; a membership none of them is on answers as if it did not exist.
    private static async Task<(Membership Membership, MembershipClientId Mine)> OwnCardAsync(IServiceProvider sp, PlatformActorId actorId, MembershipId id, CancellationToken cancellationToken)
    {
        var clients = await sp.GetRequiredService<IClientRepository>().GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        foreach (var client in clients)
        {
            var membership = await sp.GetRequiredService<IMembershipRepository>().FindAsync(id, client.TenantId, cancellationToken).ConfigureAwait(false);
            var mine = new MembershipClientId(client.Id.Value);
            if (membership is not null && membership.IsUsedBy(mine))
                return (membership, mine);
        }

        throw new InvalidOperationException("membership.not_found");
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

    internal static async Task<int> CountAheadAsync(IServiceProvider sp, IReadOnlyList<Guid> slotIds, DateTimeOffset classStartUtc, CancellationToken cancellationToken)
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
                m.IsValidToday == true, row.IsEnding, m.HasLapsed == true, row.NotStarted, row.IsPaused, row.IsFinished, space.Slug, m.Scope, PlanId: row.SourcePlanId,
                IsShared: row.IsShared, IsOwner: row.IsOwner));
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
