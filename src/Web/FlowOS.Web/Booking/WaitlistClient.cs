// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting it, so
// overlapping calls from a page and its children never share (and race on) the one circuit-scoped
// DbContext — the hazard behind #2453. See ADR-0014, #2454. Migrated as part of the «Черга» fold (#2517).
public sealed class WaitlistClient : IWaitlistClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public WaitlistClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<WaitlistDto> JoinAsync(TenantId tenantId, ClientId clientId, SlotId slotId, int slotCapacity, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        // #6379 — the rule holds when a STUDIO queues the client, not only when the teacher queues
        // themselves: an operator queueing the teacher for their own class is the same impossible roster
        // one step removed, mirroring BookingAdminClient.CreateBookingAsync's own #3006 resolve.
        var bookerIsSlotInstructor = await scope.ServiceProvider.GetRequiredService<SlotInstructorBookerCheck>()
            .ForClientAsync(tenantId, clientId.Value, slotId.Value, cancellationToken).ConfigureAwait(false);

        // #3067/#4350 — resolved inside the same child scope, so this read shares the scope's DbContext
        // rather than the circuit's (ADR-0014, the #2453 hazard this class exists to avoid).
        var slotFacts = await scope.ServiceProvider.GetRequiredService<SlotStartLookup>()
            .FindBookingFactsAsync(tenantId, slotId.Value, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.slot_not_found");

        // #11777, DEC-276 — the same refusal as the booking doors (#11776): a teacher's class the actor route holds is not the studio's to queue a client on.
        if (slotFacts.IsClosedToTheStudio(scope.ServiceProvider.GetRequiredService<IReleaseFlagGate>()))
            throw new InvalidOperationException("booking.slot_not_found");

        return await scope.ServiceProvider.GetRequiredService<JoinWaitlistHandler>()
            .HandleAsync(new JoinWaitlistCommand(tenantId, clientId, slotId, slotCapacity,
                slotFacts.StartUtc, SlotStatusIsBookingOpen: slotFacts.IsBookingOpen,
                BookerIsSlotInstructor: bookerIsSlotInstructor, SlotIsIndividual: slotFacts.IsIndividual), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<WaitlistDto?> GetEntryAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetClientWaitlistEntryHandler>()
            .HandleAsync(new GetClientWaitlistEntryQuery(tenantId, clientId, slotId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task LeaveAsync(TenantId tenantId, WaitlistEntryId entryId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LeaveWaitlistHandler>()
            .HandleAsync(new LeaveWaitlistCommand(tenantId, entryId), cancellationToken)
            .ConfigureAwait(false);
    }

    // DEC-282 (#8781) — an actor's entry names no CRM client: its id IS the person's, so the face resolves from it directly and no name is read
    // from a client that does not exist. The host's «only a number» view of such a row is the next layer's.
    private static Guid? ActorOf(WaitlistDto entry, Guid? linkedActorOfClient) =>
        entry.SubjectKind == BookingSubjectKind.PlatformActor ? entry.ClientId : linkedActorOfClient;

    public async Task<IReadOnlyList<WaitlistRowView>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var entries = await scope.ServiceProvider
            .GetRequiredService<GetTenantWaitlistInWindowQueryHandler>()
            .HandleAsync(new GetTenantWaitlistInWindowQuery(tenantId, from, to), cancellationToken)
            .ConfigureAwait(false);

        if (entries.Count == 0) return [];

        // One read per foreign module for the whole window — never one per row.
        var clients = await scope.ServiceProvider
            .GetRequiredService<GetClientsByIdsQueryHandler>()
            .HandleAsync(new GetClientsByIdsQuery(tenantId, [.. entries.Select(e => e.ClientId).Distinct()]), cancellationToken)
            .ConfigureAwait(false);

        var slots = await scope.ServiceProvider
            .GetRequiredService<GetSlotsByIdsQueryHandler>()
            .HandleAsync(new GetSlotsByIdsQuery(tenantId, [.. entries.Select(e => e.SlotId).Distinct()]), cancellationToken)
            .ConfigureAwait(false);

        var namesById = clients.ToDictionary(c => c.Id, c => $"{c.FirstName} {c.LastName}".Trim());
        var actorIdsById = clients.ToDictionary(c => c.Id, c => c.LinkedActorId);
        var slotsById = slots.ToDictionary(s => s.Id);

        return entries
            .Select(e =>
            {
                slotsById.TryGetValue(e.SlotId, out var slot);
                return new WaitlistRowView(
                    e.Id, e.ClientId, e.SlotId,
                    namesById.GetValueOrDefault(e.ClientId),
                    slot?.Title,
                    slot?.StartUtc,
                    e.Status, e.Position, e.JoinedAtUtc,
                    slot?.EndUtc,
                    actorIdsById.GetValueOrDefault(e.ClientId),
                    e.TenantId);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<WaitlistRowView>> GetForTeacherInWindowAsync(
        PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slots = await sp.GetRequiredService<GetTeacherSlotsInWindowQueryHandler>()
            .HandleAsync(new GetTeacherSlotsInWindowQuery(teacherActorId, from, to), cancellationToken)
            .ConfigureAwait(false);

        if (slots.Count == 0) return [];

        var entries = await sp.GetRequiredService<GetWaitlistForSlotsQueryHandler>()
            .HandleAsync(new GetWaitlistForSlotsQuery([.. slots.Select(s => s.Id)]), cancellationToken)
            .ConfigureAwait(false);

        if (entries.Count == 0) return [];

        // A waiting client is a CRM client of the studio whose queue they joined — one CRM read per
        // studio, never per row.
        var names = new Dictionary<Guid, string>();
        var actorIds = new Dictionary<Guid, Guid?>();
        var crm = sp.GetRequiredService<GetClientsByIdsQueryHandler>();
        foreach (var studio in entries.GroupBy(e => e.TenantId))
        {
            var clients = await crm
                .HandleAsync(new GetClientsByIdsQuery(new TenantId(studio.Key), [.. studio.Where(e => e.SubjectKind == BookingSubjectKind.Client).Select(e => e.ClientId).Distinct()]), cancellationToken)
                .ConfigureAwait(false);
            foreach (var c in clients)
            {
                names[c.Id] = $"{c.FirstName} {c.LastName}".Trim();
                actorIds[c.Id] = c.LinkedActorId;
            }
        }

        // DEC-282 (#8781) — an entry held by a PlatformActor (a student of this teacher's own class in a hall) is named by their profile, the way a venue-less
        // booking's subject is (BookingAdminClient.ComposeAsync): it has no CRM client, and the studio whose hall it is never reads this window.
        var students = sp.GetRequiredService<FlowOS.Web.Student.IStudentClient>();
        var practitioners = sp.GetRequiredService<FlowOS.Web.Practitioner.IPractitionerClient>();
        foreach (var actorId in entries.Where(e => e.SubjectKind == BookingSubjectKind.PlatformActor).Select(e => e.ClientId).Distinct())
        {
            var (name, _) = await FlowOS.Web.CRM.LinkedClientIdentityResolver
                .ResolveAsync(students, practitioners, user: null, new PlatformActorId(actorId), cancellationToken)
                .ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(name))
                names[actorId] = name;
        }

        var slotsById = slots.ToDictionary(s => s.Id);

        return entries
            .Select(e =>
            {
                slotsById.TryGetValue(e.SlotId, out var slot);
                return new WaitlistRowView(
                    e.Id, e.ClientId, e.SlotId,
                    names.GetValueOrDefault(e.ClientId),
                    slot?.Title,
                    slot?.StartUtc,
                    e.Status, e.Position, e.JoinedAtUtc,
                    slot?.EndUtc,
                    ActorOf(e, actorIds.GetValueOrDefault(e.ClientId)),
                    e.TenantId);
            })
            .ToList();
    }
}
