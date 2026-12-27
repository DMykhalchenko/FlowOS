// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Compliance.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Booking;

// #7674 / DEC-355 items 1–6 — «a class + the registered» for the people who run it. The fields live in four
// modules (Booking, Waitlist, CRM, and later Payments/Memberships) that cannot see each other, so the
// composition is here, and the VIEWER'S ROLE decides which fields exist at all — a field a role may not see is
// never read, not read and hidden.
public enum ClassRosterRole
{
    /// <summary>The class's leader — its owning practitioner, or the studio instructor linked to this person — who is not
    /// also the host of the space it is held in.</summary>
    Leader,

    /// <summary>The studio's host (owner) when they do not lead this class.</summary>
    Space,

    /// <summary>The host of the space who ALSO leads the class (board EventOwnerLeads, DEC-377 / #8350): the leader's set — the
    /// students' notes — united with the space's extras — the sum, where each person came from. One roster, never two.
    /// Appended last: the role is a value in code, not a stored number, but a reader should not have to wonder.</summary>
    LeaderAndSpace
}

public static class ClassRosterRoles
{
    /// <summary>Notes are the leader's right — whoever else the viewer also is.</summary>
    public static bool Leads(this ClassRosterRole role) => role is ClassRosterRole.Leader or ClassRosterRole.LeaderAndSpace;

    /// <summary>The sum and the source of each person are the space's fields.</summary>
    public static bool OwnsSpace(this ClassRosterRole role) => role is ClassRosterRole.Space or ClassRosterRole.LeaderAndSpace;
}

// Payment is the same four-state mark the booking card shows (BookingPaymentMarkClient): a membership-drawn seat
// is its OWN state, never counted as money, and a refunded or refund-owed charge is not «оплатили».
// Source is where the person booked (#7635, RosterEntryPoints) — the space's field, so it is null for a leader who is not also the space.
public sealed record ClassRosterRow(
    Guid BookingId, Guid ClientId, string Name, bool FirstTime, string Status, string? Note,
    BookingPaymentMark Payment, RosterEntryPoint? Source,
    // What this person paid, in kopecks — the leader's and the space's field alike («оплата кожного»); 0 unless Payment is Paid or the seat has paid part (OwedKopecks).
    long PaidKopecks = 0,
    // The person's own face (FlowOSUser.AvatarRef, an opaque media key) when the client is linked to an account that has one.
    string? FaceRef = null,
    // #11736 — what the seat still owes when it has paid only part (then Payment is AwaitingPayment and PaidKopecks is what came in); 0 for a seat that owes nothing or has paid nothing.
    long OwedKopecks = 0,
    // D52-X59/X59a — set only on a row whose name another row of this roster repeats: the phone tail by the viewer's phone rule, or «номер приховано».
    NamesakeMark? Namesake = null,
    // #12188 layer 3 (board EventStudentActions, EventDesk «Написати») — the linked account the space writes to; set only for the space's roster and only for a client with a live account (D24-K3).
    Guid? ActorId = null,
    // #12188 layer 4 (review of #12205) — what a seat with nothing settled owes on its order, for the space's «Відмітити оплату на місці»: the sum «Прийняти оплату» will take, not the list price.
    // Set only for the space's roster; a part-paid seat says its rest in OwedKopecks instead, and this stays 0 so IsPartlyPaid is not misread.
    long DueKopecks = 0,
    // D52-X69 (#12188; board EventMoveStudent) — the proposal that is still waiting for this person's answer (the space asked to move them to another class); set only for the space's roster.
    Guid? TransferProposalId = null,
    // #8369 (boards EventOwnerLeads, EventOwnerBooked) — «абонемент 3 з 8»: the visits drawn from the membership this seat was booked on, and the visits it was issued with. Null for a seat with
    // no membership and for an unlimited one, which has no total to count against.
    int? MembershipUsed = null,
    int? MembershipTotal = null,
    // #8370 — the person chose to settle at the studio: the badge «не оплачено» says «на місці» beside it.
    bool PayAtStudio = false);

// #12188 / #12097 (board EventStudentActions, D52-V2, D52-X59a) — what an expanded «Записані» row needs to reach the person, read only when the row is opened.
// Phone follows HostPhoneRule; PhoneHidden is true only when the record holds a number the rule withholds from this viewer («номер приховано»), never when there is none.
// ActorId is the linked account the in-app conversation is opened with; null for a client the space typed in, who cannot be written to in FlowOS (D24-K3).
public sealed record ClassRosterContact(string? Phone, bool PhoneHidden, Guid? ActorId);

public sealed record ClassRosterQueueRow(int Position, Guid ClientId, string Name, string? FaceRef = null);

public sealed record ClassRosterView(
    ClassRosterRole Role,
    int Capacity,
    int Registered,
    int Queued,
    int Paid,
    int OnMembership,
    int Awaiting,
    // The money received for the paid seats — the space's number; null for a leader who is not also the space. Membership seats add
    // nothing here: they are not new money.
    long? PaidKopecks,
    IReadOnlyList<ClassRosterRow> Rows,
    IReadOnlyList<ClassRosterQueueRow> Queue,
    // #7673 (R1, R3, D52-X10 Q4) — the SPACE's view of a confidential class: no rows, no queue, no money, and `Registered` is the count of everyone booked (clients and people booked by their own route) only from
    // AggregateDisclosure.MinimumGroupSize; below it `FewerThanMinimum` is true and `Registered` is 0, so a screen can say «менше 3» and never a 1 or a 2.
    bool Concealed = false,
    bool FewerThanMinimum = false,
    // #7680 (DEC-355 item 6, board EventRentOwner) — the owner of the hall sees a renter's class as a count and nothing else: no rows, no queue, no money. `Registered` is the number of everyone booked, from the first person.
    bool HallCountOnly = false,
    // #7680 layer 2 — set only with HallCountOnly: who rents the hall for this class, the rent and whether it is paid, the shelter (board EventRentOwner).
    RentedClassFacts? Rental = null);

public interface IClassRosterClient
{
    /// <summary>The roster of a class for its leader or its space's host; null for anyone else — and for a class
    /// that is not in this studio — so the answer never confirms the class has people.</summary>
    Task<ClassRosterView?> GetAsync(Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);

    /// <summary>The contact of one booked person of this class, for the host of its space only; null for anyone else, for a booking that is not on
    /// this class, and for a confidential class (whose rows the space never sees).</summary>
    Task<ClassRosterContact?> GetContactAsync(Guid tenantId, Guid slotId, Guid bookingId, PlatformActorId viewer, bool asTeacher, CancellationToken cancellationToken);

    /// <summary>«Скасувати її запис» (D52-X65 item 2): the space cancels one booking of this class, window-free, with a full refund. False for anyone but the space's host,
    /// a booking not on this class, a confidential class, and a class that has begun.</summary>
    Task<bool> CancelBySpaceAsync(Guid tenantId, Guid slotId, Guid bookingId, PlatformActorId viewer, CancellationToken cancellationToken);

    /// <summary>«Скасувати оренду» (#7680 layer 3, board RentCancel): the host of the hall cancels the rental that holds a practitioner's rented class — the class of this date, with the
    /// ordinary cancellation of the class, and the rental it sits in. The rental is found HERE from the class, never taken from the page. False for anyone but the space's host, a class that
    /// is not a rented one, a rental that is not confirmed, and a class that has begun. A default so a test double that does not care stays valid.</summary>
    Task<bool> CancelRentalAsync(Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken) => Task.FromResult(false);

    /// <summary>How many classes the cancel of the rental that holds this class takes with it (DEC-237: shown before choosing). The same guards as <see cref="CancelRentalAsync"/>; null when the cancel would be refused.</summary>
    Task<int?> CountRentalCancelClassesAsync(Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken) => Task.FromResult<int?>(null);
}

public sealed class ClassRosterClient : IClassRosterClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public ClassRosterClient(IServiceScopeFactory scopeFactory, TimeProvider? clock = null)
    {
        _scopeFactory = scopeFactory;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ClassRosterView?> GetAsync(
        Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var slot = await slots.FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.TenantId != tenant)
            return null;

        var isLeader = (slot.Owner.Kind == SlotOwnerKind.Practitioner && slot.Owner.Id == viewer.Value)
            || await sp.GetRequiredService<IsActorSlotInstructorHandler>()
                .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, viewer), cancellationToken).ConfigureAwait(false);
        var isHost = await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, viewer, cancellationToken).ConfigureAwait(false);
        if (!isLeader && !isHost)
            return null;

        var role = (isLeader, isHost) switch
        {
            (true, true) => ClassRosterRole.LeaderAndSpace,
            (true, false) => ClassRosterRole.Leader,
            _ => ClassRosterRole.Space,
        };

        var roster = await sp.GetRequiredService<GetClassRosterHandler>()
            .HandleAsync(new GetClassRosterQuery(tenant, new BookingSlotId(slotId)), cancellationToken).ConfigureAwait(false);

        var clientIds = roster.Entries.Select(e => e.ClientId.Value)
            .Concat(roster.Queue.Select(q => q.ClientId))
            .Distinct()
            .Select(id => new CrmClientId(id))
            .ToList();
        var clients = (await sp.GetRequiredService<IClientRepository>()
                .GetByIdsAsync(tenant, clientIds, cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Id.Value);
        var names = clients.ToDictionary(c => c.Key, c => c.Value.IsErased ? string.Empty : $"{c.Value.FirstName} {c.Value.LastName}".Trim());
        var faces = await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>()
            .GetManyAsync([.. clients.Values.Where(c => !c.IsErased && c.LinkedActorId is not null).Select(c => c.LinkedActorId!.Value).Distinct()], cancellationToken).ConfigureAwait(false);

        // «вперше» = no sign of an earlier class of this client in this studio: neither another non-cancelled booking on a class that has ALREADY started before this one (a booking for next week is
        // not a visit, so two future bookings do not make the earlier of them «not the first»), nor a visit Attendance recorded (#7330: a walk-in never booked). Both readings, so that a studio
        // that does not mark attendance keeps the booking answer.
        var thisStart = slot.ScheduledRange.StartUtc;
        var now = _clock.GetUtcNow();

        // shortcut: the studio's whole attended history per roster, as the client segments read it (#8286); filter by subject in SQL when a studio's history makes this slow.
        var visits = (await sp.GetRequiredService<GetStudentVisitsInTenantQueryHandler>()
                .HandleAsync(new GetStudentVisitsInTenantQuery(tenant), cancellationToken).ConfigureAwait(false))
            .ToLookup(v => v.Subject, v => v.SlotId);
        var attendedBy = roster.Entries.Select(e => e.ClientId.Value).Distinct().ToDictionary(id => id, id =>
        {
            // A person is recorded under up to two subjects: DEC-057's surrogate of the client id, and the account they are linked to.
            var attended = visits[TrustSubjectRef.From(tenant, new AttendanceClientId(id))];
            if (clients.TryGetValue(id, out var c) && c.LinkedActorId is { } actor)
                attended = attended.Concat(visits[TrustSubjectRef.From(actor)]);
            return attended.Where(s => s != slotId).ToList();
        });

        var otherIds = roster.Entries.SelectMany(e => e.OtherActiveSlotIds).Select(id => id.Value)
            .Concat(attendedBy.Values.SelectMany(s => s))
            .Distinct().ToList();
        var startedBefore = new HashSet<Guid>();
        if (otherIds.Count > 0)
        {
            var others = await slots
                .GetByIdsAsync(tenant, otherIds.Select(id => new ScheduleSlotId(id)).ToList(), cancellationToken)
                .ConfigureAwait(false);
            foreach (var o in others.Where(o => o.ScheduledRange.StartUtc < thisStart && o.ScheduledRange.StartUtc <= now))
                startedBefore.Add(o.Id.Value);
        }

        var notes = new Dictionary<Guid, string>();
        if (role.Leads())
        {
            foreach (var n in await sp.GetRequiredService<GetSlotStudentNotesHandler>()
                         .HandleAsync(new GetSlotStudentNotesQuery(tenant, new BookingSlotId(slotId)), cancellationToken)
                         .ConfigureAwait(false))
                notes[n.BookingId.Value] = n.Note;
        }

        var paymentHandler = sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>();
        var marks = new Dictionary<Guid, (BookingPaymentMark Mark, long Kopecks, long Owed)>();
        var dues = new Dictionary<Guid, long>();
        foreach (var e in roster.Entries)
        {
            if (e.MembershipId is not null)
            {
                marks[e.BookingId.Value] = (BookingPaymentMark.Membership, 0, 0);
                continue;
            }

            var status = await paymentHandler
                .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, BookingPaymentOrderId.For(e.BookingId.Value)), cancellationToken)
                .ConfigureAwait(false);
            marks[e.BookingId.Value] = BookingPaymentMarkClient.ResolveSeat(status);
            dues[e.BookingId.Value] = BookingPaymentMarkClient.SeatDue(status);
        }

        var counts = new Dictionary<Guid, (int Used, int Total)>();
        var membershipIds = roster.Entries.Where(e => e.MembershipId is not null).Select(e => e.MembershipId!.Value).Distinct().ToList();
        if (membershipIds.Count > 0)
        {
            var memberships = sp.GetRequiredService<IMembershipRepository>();
            foreach (var id in membershipIds)
            {
                var membership = await memberships.FindAsync(new MembershipId(id), tenant, cancellationToken).ConfigureAwait(false);
                if (membership is { IsUnlimited: false })
                    counts[id] = (membership.ConsumedVisits.Count, membership.RemainingVisits + membership.ConsumedVisits.Count);
            }
        }

        var proposalOf = new Dictionary<Guid, Guid>();
        if (role.OwnsSpace() && roster.Entries.Count > 0)
        {
            foreach (var proposal in await sp.GetRequiredService<IBookingRepository>()
                         .GetOpenTransferProposalsForBookingsAsync([.. roster.Entries.Select(e => e.BookingId)], now, cancellationToken).ConfigureAwait(false))
                proposalOf.TryAdd(proposal.TransferFromBookingId!.Value, proposal.Id.Value);
        }

        string NameOf(Guid clientId) => names.GetValueOrDefault(clientId, string.Empty);
        Guid? ActorOf(Guid clientId) => clients.TryGetValue(clientId, out var c) && !c.IsErased ? c.LinkedActorId?.Value : null;
        string? FaceOf(Guid clientId) => clients.TryGetValue(clientId, out var c) && !c.IsErased && c.LinkedActorId is { } actor ? faces.GetValueOrDefault(actor.Value) : null;

        var rows = roster.Entries
            .Select(e => new ClassRosterRow(
                e.BookingId.Value,
                e.ClientId.Value,
                NameOf(e.ClientId.Value),
                !e.OtherActiveSlotIds.Any(o => startedBefore.Contains(o.Value)) && !attendedBy[e.ClientId.Value].Any(startedBefore.Contains),
                e.Status,
                notes.GetValueOrDefault(e.BookingId.Value),
                marks[e.BookingId.Value].Mark,
                role.OwnsSpace() ? RosterEntryPoints.Of(e.Attribution, e.BookedThrough) : null,
                marks[e.BookingId.Value].Mark == BookingPaymentMark.Paid || marks[e.BookingId.Value].Owed > 0 ? marks[e.BookingId.Value].Kopecks : 0,
                FaceOf(e.ClientId.Value),
                marks[e.BookingId.Value].Owed,
                ActorId: role.OwnsSpace() ? ActorOf(e.ClientId.Value) : null,
                DueKopecks: role.OwnsSpace() ? dues.GetValueOrDefault(e.BookingId.Value) : 0,
                TransferProposalId: proposalOf.TryGetValue(e.BookingId.Value, out var waiting) ? waiting : null,
                MembershipUsed: e.MembershipId is { } used && counts.TryGetValue(used, out var usedCount) ? usedCount.Used : null,
                MembershipTotal: e.MembershipId is { } total && counts.TryGetValue(total, out var totalCount) ? totalCount.Total : null,
                PayAtStudio: e.PayAtStudioChosen))
            .ToList();

        var queue = roster.Queue
            .OrderBy(q => q.Position)
            .Select(q => new ClassRosterQueueRow(q.Position, q.ClientId, NameOf(q.ClientId), FaceOf(q.ClientId)))
            .ToList();

        var paidKopecks = role.OwnsSpace()
            ? roster.Entries.Where(e => marks[e.BookingId.Value].Mark == BookingPaymentMark.Paid || marks[e.BookingId.Value].Owed > 0).Sum(e => marks[e.BookingId.Value].Kopecks)
            : (long?)null;

        // #7673 — one reading of «is this class confidential» (ClassConfidentiality; the discipline and audience inputs join here when they are wired). The leader keeps the roster; the space
        // gets a count from three. Clients booked before the switch was turned on are still rows in the database and are counted, never shown.
        if (!role.Leads() && IsRentedClass(slot, sp) && !slot.IsConfidential)
        {
            // D52-X85 (INV-PRIV-003) — the hall's owner reads a number only from three people, like a confidential class; below it «менше 3», never a 1 or a 2.
            var booked = rows.Count + roster.ActorSeatCount;
            var countable = AggregateDisclosure.IsDisclosable(booked);
            return new ClassRosterView(
                role, slot.Capacity ?? 0, countable ? booked : 0, 0, 0, 0, 0,
                PaidKopecks: null, Rows: [], Queue: [], FewerThanMinimum: !countable, HallCountOnly: true,
                Rental: await RentedClassFactsReader.ReadAsync(sp, slot, tenant, cancellationToken).ConfigureAwait(false));
        }

        if (slot.IsConfidential && !role.Leads())
        {
            var everyone = rows.Count + roster.ActorSeatCount;
            var disclosable = AggregateDisclosure.IsDisclosable(everyone);
            return new ClassRosterView(
                role, slot.Capacity ?? 0, disclosable ? everyone : 0, 0, 0, 0, 0,
                PaidKopecks: null, Rows: [], Queue: [], Concealed: true, FewerThanMinimum: !disclosable);
        }

        // Asked only of the rows a viewer is shown — a concealed class returned above without reading anyone's phone.
        rows = await MarkNamesakesAsync(sp, tenant, viewer, rows, clients, cancellationToken).ConfigureAwait(false);

        return new ClassRosterView(
            role, slot.Capacity ?? 0, rows.Count, queue.Count,
            rows.Count(r => r.Payment == BookingPaymentMark.Paid),
            rows.Count(r => r.Payment == BookingPaymentMark.Membership),
            rows.Count(r => r.Payment == BookingPaymentMark.AwaitingPayment),
            paidKopecks, rows, queue);
    }

    // A practitioner's class held in a studio's hall whose students book through their own route: they are the renter's, not the hall's (DEC-355 item 6, DEC-362 B-5).
    internal static bool IsRentedClass(ScheduleSlot slot, IServiceProvider sp) =>
        slot.TenantId is not null
        && ActorSlotBooker.IsActorRouteOfHallClass(slot.Owner.Kind == SlotOwnerKind.Practitioner, slot.IsConfidential, sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>());

    public async Task<ClassRosterContact?> GetContactAsync(
        Guid tenantId, Guid slotId, Guid bookingId, PlatformActorId viewer, bool asTeacher, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.TenantId != tenant || slot.IsConfidential || IsRentedClass(slot, sp))
            return null;

        // The row actions are the space's (board EventTeacher draws none for a leader, D52-X43 / DEC-416), so only its host is answered.
        if (!await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, viewer, cancellationToken).ConfigureAwait(false))
            return null;

        var roster = await sp.GetRequiredService<GetClassRosterHandler>()
            .HandleAsync(new GetClassRosterQuery(tenant, new BookingSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (roster.Entries.FirstOrDefault(e => e.BookingId.Value == bookingId) is not { } entry)
            return null;

        var client = (await sp.GetRequiredService<IClientRepository>()
                .GetByIdsAsync(tenant, [new CrmClientId(entry.ClientId.Value)], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(c => c.Id.Value == entry.ClientId.Value);
        if (client is null || client.IsErased)
            return null;

        var dto = ClientDto.From(client);
        var release = sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        // D52-X65 item 3 — the host who leads this class with her Host facet off reads it as its teacher: the teacher ↔ student rule (DEC-153), never the space's. Only ever
        // NARROWER than the host's own rule, so the client's word for it cannot widen what she sees.
        var phone = asTeacher
            ? await FlowOS.Web.CRM.HostPhoneRule.ForViewerAsync(sp, release, dto, viewer, host: false, cancellationToken).ConfigureAwait(false)
            : await FlowOS.Web.CRM.HostPhoneRule.ForViewerAsync(sp, release, tenant, dto, viewer, cancellationToken).ConfigureAwait(false);

        // #3128/#6142 (DEC-153 item 3) — the read that RETURNS a contact is audited, as the sign-up list's is; a row whose number is withheld discloses nothing.
        if (phone is not null)
        {
            await sp.GetRequiredService<RecordContactDisclosureHandler>().HandleAsync(
                new RecordContactDisclosureCommand(tenant, viewer, DisclosedSubjectRef.ForScheduleSlot(slotId)),
                cancellationToken).ConfigureAwait(false);
        }

        return new ClassRosterContact(phone, phone is null && !string.IsNullOrWhiteSpace(dto.Phone), client.LinkedActorId?.Value);
    }

    public async Task<bool> CancelBySpaceAsync(Guid tenantId, Guid slotId, Guid bookingId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.TenantId != tenant || slot.IsConfidential || IsRentedClass(slot, sp) || slot.ScheduledRange.StartUtc <= _clock.GetUtcNow())
            return false;
        if (!await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, viewer, cancellationToken).ConfigureAwait(false))
            return false;

        try
        {
            await sp.GetRequiredService<CancelBookingBySpaceHandler>().HandleAsync(
                new CancelBookingBySpaceCommand(tenant, new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(bookingId), new BookingSlotId(slotId), slot.ScheduledRange.StartUtc),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.not_found")
        {
            // A booking id that is not on this class (or not in this space) is refused like any other stranger: nothing is cancelled.
            return false;
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Any other refusal of the domain (the class began between the check above and the save, e.g.): nothing was cancelled, and the sheet says so.
            return false;
        }

        return true;
    }

    public async Task<int?> CountRentalCancelClassesAsync(Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        if (await RentalToCancelAsync(sp, tenant, slotId, viewer, cancellationToken).ConfigureAwait(false) is not { } requestId)
            return null;

        try
        {
            var preview = await sp.GetRequiredService<FlowOS.Web.Leasing.CancelHallRentalOperation>().PreviewAsync(
                tenant, new FlowOS.Modules.Leasing.Domain.Rentals.HallRentalRequestId(requestId), FlowOS.Modules.Leasing.Domain.Rentals.RentalParty.Landlord, viewer, cancellationToken).ConfigureAwait(false);
            return preview.ClassCount;
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return null;
        }
    }

    // The guards of «Скасувати оренду», in one place for the count and the cancel: the host of the hall's studio, a rented class that has not begun, and the rental found from the class.
    private async Task<Guid?> RentalToCancelAsync(IServiceProvider sp, TenantId tenant, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.TenantId != tenant || slot.IsConfidential || !IsRentedClass(slot, sp) || slot.ScheduledRange.StartUtc <= _clock.GetUtcNow())
            return null;
        if (!await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, viewer, cancellationToken).ConfigureAwait(false))
            return null;

        return (await RentedClassFactsReader.ReadAsync(sp, slot, tenant, cancellationToken).ConfigureAwait(false))?.RequestId;
    }

    public async Task<bool> CancelRentalAsync(Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        if (await RentalToCancelAsync(sp, tenant, slotId, viewer, cancellationToken).ConfigureAwait(false) is not { } requestId)
            return false;

        try
        {
            // A landlord who cancels is never charged for it (D18), and cannot move the teacher's class online (it has no link of hers): only the ordinary cancellation is the hall's to give.
            await sp.GetRequiredService<FlowOS.Web.Leasing.CancelHallRentalOperation>().HandleAsync(
                new FlowOS.Web.Leasing.CancelHallRentalOperationCommand(
                    tenant, new FlowOS.Modules.Leasing.Domain.Rentals.HallRentalRequestId(requestId), FlowOS.Modules.Leasing.Domain.Rentals.RentalParty.Landlord, viewer,
                    FlowOS.Web.Leasing.RentalCancellationClassChoice.CancelClasses),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return false;
        }

        return true;
    }

    // D52-X59/X59a — two rows with one name are told apart by the phone tail, and only by it: the rows nobody repeats are untouched, and no phone is read for them. The tail follows the SAME
    // rule as the full number (HostPhoneRule), so a student who did not open the phone to this viewer shows no digits at all. A read that fails is «номер приховано», never the card's failure.
    private static async Task<List<ClassRosterRow>> MarkNamesakesAsync(
        IServiceProvider sp, TenantId tenant, PlatformActorId viewer, List<ClassRosterRow> rows,
        IReadOnlyDictionary<Guid, FlowOS.Modules.CRM.Domain.Aggregates.Client> clients, CancellationToken cancellationToken)
    {
        var namesakes = Namesakes.Find([.. rows.Select(r => r.Name)]);
        if (namesakes.Count == 0)
            return rows;

        var release = sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        var marked = new List<ClassRosterRow>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!namesakes.Contains(i))
            {
                marked.Add(row);
                continue;
            }

            string? tail = null;
            if (clients.TryGetValue(row.ClientId, out var client) && !client.IsErased)
            {
                try
                {
                    var phone = await FlowOS.Web.CRM.HostPhoneRule.ForViewerAsync(sp, release, tenant, ClientDto.From(client), viewer, cancellationToken).ConfigureAwait(false);
                    tail = phone is null ? null : FlowOS.Web.Account.PhoneClaimMasks.Tail(phone);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    tail = null;
                }
            }

            marked.Add(row with { Namesake = new NamesakeMark(tail) });
        }

        return marked;
    }
}
