// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.CRM;

public interface IClientVisitsClient
{
    // #8286 — per client of this studio: when they first and last came and how often, from the sealed classes they
    // were Present at as a Student. A client who never came is ABSENT from the result (no zero is invented).
    Task<IReadOnlyDictionary<Guid, ClientVisitSummary>> GetSummariesAsync(
        TenantId tenantId, IReadOnlyCollection<ClientDto> clients, CancellationToken cancellationToken);
}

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
}
