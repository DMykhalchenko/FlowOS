// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using Seat = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.CRM;

// SCOPE-ISOLATED (ADR-0014): one fresh DI child scope per call, like CrmAdminClient — the «Клієнти» cell loads
// beside other cells on the circuit's DbContext, and two overlapping reads on one context crash.
//
// The module that knows who came (Attendance) keeps no time, and the one that knows when the class was
// (Scheduling) knows no attendance — the Web layer joins them by slot id, as the profile's attended list does.
// The time of a visit is the slot's start AFTER any move (FeedSlotDto.StartUtc), not when the booking was made
// or the part was marked.
//
// A person is matched by BOTH subjects they can have been recorded under: the platform account they are linked
// to, and DEC-057's tenant-local surrogate keyed by their client id — a walk-in recorded before they had an
// account, or one who never gets one. The two are merged by slot, so a class is counted once.
public sealed class ClientVisitsClient : IClientVisitsClient
{
    private const int SlotLookupChunk = 500;

    private readonly IServiceScopeFactory _scopeFactory;

    public ClientVisitsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyDictionary<Guid, ClientVisitSummary>> GetSummariesAsync(
        TenantId tenantId, IReadOnlyCollection<ClientDto> clients, CancellationToken cancellationToken)
    {
        if (clients.Count == 0)
            return new Dictionary<Guid, ClientVisitSummary>();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var visits = await sp.GetRequiredService<GetStudentVisitsInTenantQueryHandler>()
            .HandleAsync(new GetStudentVisitsInTenantQuery(tenantId), cancellationToken).ConfigureAwait(false);

        var slotsBySubject = visits
            .GroupBy(v => v.Subject)
            .ToDictionary(g => g.Key, g => g.Select(v => v.SlotId).Distinct().ToList());

        var slotsByClient = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var client in clients)
        {
            var slots = new HashSet<Guid>();
            if (slotsBySubject.TryGetValue(TrustSubjectRef.From(tenantId, new AttendanceClientId(client.Id)), out var surrogateSlots))
                slots.UnionWith(surrogateSlots);
            if (client.LinkedActorId is { } actorId
                && slotsBySubject.TryGetValue(TrustSubjectRef.From(new PlatformActorId(actorId)), out var accountSlots))
                slots.UnionWith(accountSlots);
            if (slots.Count > 0)
                slotsByClient[client.Id] = slots;
        }

        if (slotsByClient.Count == 0)
            return new Dictionary<Guid, ClientVisitSummary>();

        // One chunk at a time ON PURPOSE: every handler in this scope shares one DbContext, and two overlapping reads on it crash (ADR-0014).
        var starts = new Dictionary<Guid, DateTimeOffset>();
        var slotHandler = sp.GetRequiredService<GetSlotsByIdsQueryHandler>();
        foreach (var chunk in slotsByClient.Values.SelectMany(s => s).Distinct().Chunk(SlotLookupChunk))
        {
            var found = await slotHandler.HandleAsync(new GetSlotsByIdsQuery(tenantId, chunk), cancellationToken).ConfigureAwait(false);
            // #7673 (R3c, D52-X10) — a visit to a confidential class is nobody's count but the leader's: a client who attended one as an account would otherwise read in the space's list as «came 3 times».
            foreach (var slot in found.Where(s => !s.Confidential))
                starts[slot.Id] = slot.StartUtc;
        }

        var summaries = new Dictionary<Guid, ClientVisitSummary>();
        foreach (var (clientId, slots) in slotsByClient)
        {
            var times = slots.Where(starts.ContainsKey).Select(s => starts[s]).ToList();
            if (times.Count > 0)
                summaries[clientId] = new ClientVisitSummary(times.Min(), times.Max(), times.Count);
        }

        return summaries;
    }

    public async Task<IReadOnlyList<StudentVisit>> GetVisitsAsync(TenantId tenantId, ClientDto client, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var subjects = new List<TrustSubjectRef> { TrustSubjectRef.From(tenantId, new AttendanceClientId(client.Id)) };
        if (client.LinkedActorId is { } linked)
            subjects.Add(TrustSubjectRef.From(new PlatformActorId(linked)));

        var attended = new HashSet<Guid>();
        foreach (var subject in subjects)
        {
            attended.UnionWith(await sp.GetRequiredService<GetAttendedSlotIdsBySubjectInTenantQueryHandler>()
                .HandleAsync(new GetAttendedSlotIdsBySubjectInTenantQuery(tenantId, subject), cancellationToken).ConfigureAwait(false));
        }

        // A person books as the space's client or as themselves; the slots are then read inside this tenant only, so a seat elsewhere falls out.
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var seats = new List<Seat>(await bookings.FindAllByClientAsync(tenantId, new BookingClientId(client.Id), cancellationToken).ConfigureAwait(false));
        if (client.LinkedActorId is { } actor)
            seats.AddRange(await bookings.FindByActorSubjectAsync(new PlatformActorId(actor), cancellationToken).ConfigureAwait(false));
        var seatsBySlot = seats.ToLookup(b => b.SlotId.Value);

        var slots = new Dictionary<Guid, FeedSlotDto>();
        foreach (var chunk in attended.Concat(seatsBySlot.Select(g => g.Key)).Distinct().Chunk(SlotLookupChunk))
        {
            var found = await sp.GetRequiredService<GetSlotsByIdsQueryHandler>().HandleAsync(new GetSlotsByIdsQuery(tenantId, chunk), cancellationToken).ConfigureAwait(false);
            // The same rule as the count's (#7673): a confidential class is nobody's to see but the leader's.
            foreach (var slot in found.Where(s => !s.Confidential))
                slots[slot.Id] = slot;
        }

        var outcomes = new Dictionary<Guid, StudentVisitOutcome>();
        var occurrences = sp.GetRequiredService<IActOccurrenceRepository>();
        foreach (var slot in slots.Values)
        {
            if (attended.Contains(slot.Id))
                outcomes[slot.Id] = StudentVisitOutcome.Came;
            // A missed or cancelled seat in a class a teacher holds in a rented hall is between the student and that teacher.
            else if (slot.StartUtc <= now && slot.PractitionerOwnerActorId is null
                && await MissedOrCancelledAsync(occurrences, tenantId, slot, [.. seatsBySlot[slot.Id]], subjects, cancellationToken).ConfigureAwait(false) is { } outcome)
                outcomes[slot.Id] = outcome;
        }

        var listed = outcomes.Keys.Select(id => slots[id]).ToList();
        var hallIds = listed.Where(s => s.HallId is not null).Select(s => s.HallId!.Value).Distinct().ToList();
        var halls = hallIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await sp.GetRequiredService<IHallNameLookup>().GetNamesAsync(hallIds, cancellationToken).ConfigureAwait(false);

        return [.. listed
            .OrderByDescending(s => s.StartUtc)
            .Select(s => new StudentVisit(s.Id, s.StartUtc, s.Title, s.HallId is { } hall ? halls.GetValueOrDefault(hall) : null, s.Format == nameof(ClassFormat.Online), outcomes[s.Id]))];
    }

    private static async Task<StudentVisitOutcome?> MissedOrCancelledAsync(
        IActOccurrenceRepository occurrences, TenantId tenantId, FeedSlotDto slot, IReadOnlyList<Seat> seats, List<TrustSubjectRef> subjects, CancellationToken cancellationToken)
    {
        if (seats.Any(b => b.Status == BookingStatus.Confirmed))
        {
            // Not marked yet says nothing: only the leader's own «not here» is a miss.
            var occurrence = await occurrences.FindBySlotAsync(new AttendanceSlotId(slot.Id), tenantId, cancellationToken).ConfigureAwait(false);
            return occurrence?.Parts.Any(p => p.Fulfilment == PartFulfilment.NotFulfilled && p.Subject is { } who && subjects.Contains(who)) == true ? StudentVisitOutcome.Missed : null;
        }

        return slot.Status != nameof(ScheduleSlotStatus.Cancelled) && seats.Any(b => b.ConfirmedAtUtc is not null && PeopleClient.OwnCancellationCodes.Contains(b.CancellationReasonCode))
            ? StudentVisitOutcome.Cancelled
            : null;
    }
}
