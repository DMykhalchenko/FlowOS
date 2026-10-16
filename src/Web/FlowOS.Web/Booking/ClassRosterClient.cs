// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Booking;

// #7674 / DEC-355 items 1–6 — «a class + the registered» for the people who run it. The fields live in four
// modules (Booking, Waitlist, CRM, and later Payments/Memberships) that cannot see each other, so the
// composition is here, and the VIEWER'S ROLE decides which fields exist at all — a field a role may not see is
// never read, not read and hidden.
public enum ClassRosterRole
{
    /// <summary>The class's leader — its owning practitioner, or the studio instructor linked to this person.
    /// A studio host who is ALSO the linked instructor reads as the leader (the wider role), as in #7675.</summary>
    Leader,

    /// <summary>The studio's host (owner) when they do not lead this class.</summary>
    Space
}

public sealed record ClassRosterRow(Guid BookingId, Guid ClientId, string Name, bool FirstTime, string Status, string? Note);

public sealed record ClassRosterQueueRow(int Position, Guid ClientId, string Name);

public sealed record ClassRosterView(
    ClassRosterRole Role,
    int Capacity,
    int Registered,
    int Queued,
    IReadOnlyList<ClassRosterRow> Rows,
    IReadOnlyList<ClassRosterQueueRow> Queue);

public interface IClassRosterClient
{
    /// <summary>The roster of a class for its leader or its space's host; null for anyone else — and for a class
    /// that is not in this studio — so the answer never confirms the class has people.</summary>
    Task<ClassRosterView?> GetAsync(Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);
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
        var role = isLeader ? ClassRosterRole.Leader : ClassRosterRole.Space;
        if (!isLeader
            && !await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, viewer, cancellationToken).ConfigureAwait(false))
            return null;

        var roster = await sp.GetRequiredService<GetClassRosterHandler>()
            .HandleAsync(new GetClassRosterQuery(tenant, new BookingSlotId(slotId)), cancellationToken).ConfigureAwait(false);

        var clientIds = roster.Entries.Select(e => e.ClientId.Value)
            .Concat(roster.Queue.Select(q => q.ClientId))
            .Distinct()
            .Select(id => new CrmClientId(id))
            .ToList();
        var names = (await sp.GetRequiredService<IClientRepository>()
                .GetByIdsAsync(tenant, clientIds, cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Id.Value, c => c.IsErased ? string.Empty : $"{c.FirstName} {c.LastName}".Trim());

        // «вперше» = no other non-cancelled booking of this client in this studio on a class that has ALREADY
        // started and started earlier than this one. A booking for next week is not a visit, so two future
        // bookings do not make the earlier of them «not the first» (Tesseract's edge on the design note).
        var thisStart = slot.TimeRange.StartUtc;
        var now = _clock.GetUtcNow();
        var otherIds = roster.Entries.SelectMany(e => e.OtherActiveSlotIds).Distinct().ToList();
        var startedBefore = new HashSet<Guid>();
        if (otherIds.Count > 0)
        {
            var others = await slots
                .GetByIdsAsync(tenant, otherIds.Select(id => new ScheduleSlotId(id.Value)).ToList(), cancellationToken)
                .ConfigureAwait(false);
            foreach (var o in others.Where(o => o.TimeRange.StartUtc < thisStart && o.TimeRange.StartUtc <= now))
                startedBefore.Add(o.Id.Value);
        }

        var notes = new Dictionary<Guid, string>();
        if (role == ClassRosterRole.Leader)
        {
            foreach (var n in await sp.GetRequiredService<GetSlotStudentNotesHandler>()
                         .HandleAsync(new GetSlotStudentNotesQuery(tenant, new BookingSlotId(slotId)), cancellationToken)
                         .ConfigureAwait(false))
                notes[n.BookingId.Value] = n.Note;
        }

        string NameOf(Guid clientId) => names.GetValueOrDefault(clientId, string.Empty);

        var rows = roster.Entries
            .Select(e => new ClassRosterRow(
                e.BookingId.Value,
                e.ClientId.Value,
                NameOf(e.ClientId.Value),
                !e.OtherActiveSlotIds.Any(o => startedBefore.Contains(o.Value)),
                e.Status,
                notes.GetValueOrDefault(e.BookingId.Value)))
            .ToList();

        var queue = roster.Queue
            .OrderBy(q => q.Position)
            .Select(q => new ClassRosterQueueRow(q.Position, q.ClientId, NameOf(q.ClientId)))
            .ToList();

        return new ClassRosterView(role, slot.Capacity, rows.Count, queue.Count, rows, queue);
    }
}
