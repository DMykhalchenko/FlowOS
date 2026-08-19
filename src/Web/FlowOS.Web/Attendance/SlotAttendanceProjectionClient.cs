// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Attendance;

/// <summary>
/// Projects a sealed class's attendance outcome into the feed (#3110), so a past row can say what it was
/// to the viewer. Read-only, batched per tenant.
/// </summary>
public interface ISlotAttendanceProjectionClient
{
    /// <summary>
    /// The outcome for each of <paramref name="slotIds"/> in one tenant. A slot with no occurrence, or an
    /// occurrence not yet sealed, maps to <see cref="SlotAttendanceOutcome.NotSealed"/> — it holds no
    /// verdict, which is a DISTINCT case from a sealed occurrence recording absence (#3110 DoD).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, SlotAttendanceOutcome>> ForSlotsAsync(
        Guid tenantId, IReadOnlyList<Guid> slotIds, CancellationToken cancellationToken);
}

/// <summary>
/// One class's sealed outcome. <see cref="MarkFor"/> answers the viewer's own participation (from the
/// part keyed by their actor, NEVER from a booking); <see cref="PresentCount"/> answers the host's count.
/// An unsealed occurrence yields <see cref="ViewerAttendanceMark.Unknown"/> and a null count by
/// construction, so a class nobody ever marked can never read «Пропущено».
/// </summary>
public sealed record SlotAttendanceOutcome(bool Sealed, IReadOnlyDictionary<Guid, PartFulfilment> StudentFulfilment)
{
    public static readonly SlotAttendanceOutcome NotSealed = new(false, new Dictionary<Guid, PartFulfilment>());

    public ViewerAttendanceMark MarkFor(Guid viewerActorId)
    {
        // Match FORWARD, not by reading the opaque back as an actor id (DEC-022 / review #3136). The part's
        // key is a TrustSubjectRef.Opaque; wrap the viewer the SAME way and compare the two opaques, exactly
        // as SealedVisitConsumptionAdapter (#3120) does. They are equal today only because
        // From(actor).Opaque == actor.Value — assuming that in the comparison is the coupling DEC-022 forbids.
        var viewerOpaque = TrustSubjectRef.From(new PlatformActorId(viewerActorId)).Opaque;
        if (!Sealed || !StudentFulfilment.TryGetValue(viewerOpaque, out var fulfilment))
            return ViewerAttendanceMark.Unknown;

        return fulfilment switch
        {
            PartFulfilment.Present => ViewerAttendanceMark.Attended,
            PartFulfilment.NotFulfilled => ViewerAttendanceMark.Missed,
            // Pending survives into a sealed occurrence only in theory (Seal refuses pending parts), so a
            // verdict we cannot read is «no verdict», never a miss.
            _ => ViewerAttendanceMark.Unknown,
        };
    }

    public int? PresentCount => Sealed
        ? StudentFulfilment.Count(kv => kv.Value == PartFulfilment.Present)
        : null;
}

internal sealed class SlotAttendanceProjectionClient : ISlotAttendanceProjectionClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    // A fresh child scope per call (ADR-0014 / #2453): a feed loads on a Blazor circuit, and one circuit
    // is one DI scope, so resolving these query handlers from the circuit would share its DbContext with
    // every component on screen and race the next query against it. Same reasoning as
    // SealedVisitConsumptionAdapter (#3120).
    public SlotAttendanceProjectionClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyDictionary<Guid, SlotAttendanceOutcome>> ForSlotsAsync(
        Guid tenantId, IReadOnlyList<Guid> slotIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, SlotAttendanceOutcome>(slotIds.Count);
        if (slotIds.Count == 0)
            return result;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var findBySlot = sp.GetRequiredService<FindOccurrenceBySlotQueryHandler>();
        var getOccurrence = sp.GetRequiredService<GetActOccurrenceQueryHandler>();
        var tenant = new TenantId(tenantId);

        foreach (var slotId in slotIds.Distinct())
        {
            var occurrenceId = await findBySlot
                .HandleAsync(new FindOccurrenceBySlotQuery(tenant, new SlotId(slotId)), cancellationToken)
                .ConfigureAwait(false);
            if (occurrenceId is null)
            {
                result[slotId] = SlotAttendanceOutcome.NotSealed;
                continue;
            }

            var occurrence = await getOccurrence
                .HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId.Value)), cancellationToken)
                .ConfigureAwait(false);

            if (occurrence is null || occurrence.Status != OccurrenceStatus.Sealed)
            {
                result[slotId] = SlotAttendanceOutcome.NotSealed;
                continue;
            }

            // Only the STUDENT parts — a class's attendance is who came to learn, not the host/teacher's
            // own conduct part. Subject is the actor's opaque id; the viewer match keys on it, never on a
            // booking. Duplicate subjects cannot occur (one part per subject per role), but guard the
            // dictionary build anyway so a data anomaly cannot throw during a feed load.
            var studentFulfilment = new Dictionary<Guid, PartFulfilment>();
            foreach (var part in occurrence.Parts)
            {
                if (part.Role == ActRole.Student && part.Subject is { } subject)
                    studentFulfilment[subject] = part.Fulfilment;
            }

            result[slotId] = new SlotAttendanceOutcome(true, studentFulfilment);
        }

        return result;
    }
}
