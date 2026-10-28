// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Commands;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

// +1 mastery per completed event (avatar-nebula-ring.md §Growth, TRC-AVATAR-001).
//
// This is the FIRST outbox consumer of any Attendance event — until now every occurrence event reached
// the outbox and was marked handled-with-no-subscriber. It lives in the Web layer because Web is the
// composition root: Practitioner must not reference Attendance (AGENTS.md).
//
// It is deliberately NOT a trust-ledger append. A background principal may never append to the ledger
// (trust.system_actor_prohibited, invariant 3), and mastery is not trust in the first place (RES-007) —
// see DisciplineMastery for the full reasoning.
public sealed class OccurrenceSealedMasteryHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OccurrenceSealedMasteryHandler> _logger;

    public OccurrenceSealedMasteryHandler(
        IServiceScopeFactory scopeFactory,
        ILogger<OccurrenceSealedMasteryHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Attendance.Domain.Events.OccurrenceSealed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<OccurrenceSealedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.occurrence_sealed_unreadable");

        using var scope = _scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;

        var occurrence = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(
                new GetActOccurrenceQuery(
                    payload.TenantId,
                    new ActOccurrenceId(payload.OccurrenceId.Value)),
                cancellationToken)
            .ConfigureAwait(false);

        if (occurrence is null)
            return;

        // A slot authored before the discipline was denormalized onto the occurrence (#2093) carries
        // none. Mastery is per-discipline, so there is nothing to credit and nothing to guess.
        // DEC-384 — a class of several parts credits each distinct practice of its parts once (the occurrence remembers them as they stood when it opened); a class of one
        // practice credits just its discipline, exactly as before.
        var disciplines = occurrence.CreditedDisciplines ?? (string.IsNullOrWhiteSpace(occurrence.Discipline) ? [] : [occurrence.Discipline]);
        if (disciplines.Count == 0)
        {
            _logger.LogDebug(
                "Occurrence {OccurrenceId} sealed with no discipline; no mastery credited.",
                occurrence.OccurrenceId);
            return;
        }

        var increment = sp.GetRequiredService<RecordDisciplineMasteryIncrementHandler>();

        // EVERY present participant is credited, whatever their role — the teacher practised the class
        // they ran and the student practised the class they attended. This deliberately differs from
        // SealedPresences (students only), which answers a MONEY question: who does this class charge.
        // Mastery is not money, and #2523's "you cannot attend what you run" does not apply to practice.
        var credited = occurrence.Parts
            .Where(p => p.Fulfilment == PartFulfilment.Present && p.Subject is not null)
            .Select(p => p.Subject!.Value)
            .Distinct()
            .ToList();

        foreach (var subject in credited)
        {
            foreach (var discipline in disciplines)
            {
                // DEC-022 Open Q1 — TrustSubjectRef.Opaque is currently the PlatformActorId value itself
                // (identity, see TrustReflectionClient). If that question ever resolves to a separately
                // derived pseudonym, this mapping becomes wrong and must go through the derivation instead.
                await increment.HandleAsync(
                    new RecordDisciplineMasteryIncrementCommand(
                        new PlatformActorId(subject),
                        discipline,
                        occurrence.OccurrenceId),
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // TenantId is null for a class with no studio (DEC-364). Mastery is a person's, never a tenant's, so such an occurrence is credited like any other.
    private sealed record OccurrenceSealedPayload(ActOccurrenceId OccurrenceId, TenantId? TenantId);
}
