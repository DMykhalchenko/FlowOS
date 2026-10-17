// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Relationships;

// DEC-097 — appends the append-only TeacherClientAct chain from a sealed occurrence. Lives in the Web
// composition root because it composes Attendance (the fact of the act), CRM (the client's tenant-side
// record, for a first-contact display label only) and Relationships (the portable chain) — no module
// may reference another's internals (AGENTS.md).
//
// A second, independent IOutboxEventHandler on OccurrenceSealed, alongside OccurrenceSealedMasteryHandler
// — the drainer fans the same event out to every registered subscriber.
//
// Unlike TrustEligibilityLedgerComposer's direct-call wiring (Practitioner.TrustLedger.AppendActEntry
// forbids a background/outbox caller, #4370), an outbox-driven append IS the decided mechanism here
// (DEC-097, owner ruling Q3): this store is relationship metadata, not an economically consequential
// trust score.
public sealed class OccurrenceSealedTeacherClientActHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OccurrenceSealedTeacherClientActHandler> _logger;

    public OccurrenceSealedTeacherClientActHandler(
        IServiceScopeFactory scopeFactory,
        ILogger<OccurrenceSealedTeacherClientActHandler> logger)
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

        var tenantId = payload.TenantId;
        var occurrence = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(new GetActOccurrenceQuery(tenantId, new ActOccurrenceId(payload.OccurrenceId.Value)), cancellationToken)
            .ConfigureAwait(false);

        if (occurrence is null)
            return;

        var present = occurrence.Parts.Where(p => p.Fulfilment == PartFulfilment.Present && p.Subject is not null).ToList();

        // INV-REL-006 — the acting side is only ever Host/Teacher (TeacherClientActRole has no Student
        // member at all, so this partition is the only place the invariant can be violated, and it can't
        // be violated by construction once partitioned this way).
        var actingSides = present.Where(p => p.Role is ActRole.Host or ActRole.Teacher).ToList();
        var clientSides = present.Where(p => p.Role == ActRole.Student).ToList();

        if (actingSides.Count == 0 || clientSides.Count == 0)
            return;

        var clientRepository = sp.GetRequiredService<IClientRepository>();
        var appendHandler = sp.GetRequiredService<AppendTeacherClientActHandler>();

        foreach (var actingPart in actingSides)
        {
            var teacherId = new PlatformActorId(actingPart.Subject!.Value);
            var edgeKind = actingPart.Role == ActRole.Teacher
                ? TeacherClientActRole.Teacher
                : TeacherClientActRole.Host;

            foreach (var clientPart in clientSides)
            {
                var clientActorId = new PlatformActorId(clientPart.Subject!.Value);

                // Best-effort, first-contact-only label (DEC-097) — resolved from the tenant's own CRM
                // record for this occurrence, never cached beyond TeacherClientProfile's one-time
                // snapshot. Null (no label) degrades gracefully to the count-only display the design
                // already treats as acceptable.
                // A class with no studio has no tenant CRM to look in, and the attendance of such a class is never written into one (INV-REL-002,
                // DEC-364): the act is platform-scoped, so only this best-effort label is skipped, never the act.
                var client = tenantId is { } studio
                    ? await clientRepository.FindByLinkedActorAsync(studio, clientActorId, cancellationToken).ConfigureAwait(false)
                    : null;

                await appendHandler.HandleAsync(
                    new AppendTeacherClientActCommand(
                        teacherId,
                        clientActorId,
                        edgeKind,
                        occurrence.OccurrenceId,
                        payload.OccurredAtUtc,
                        client?.FirstName),
                    cancellationToken).ConfigureAwait(false);
            }
        }

        _logger.LogDebug(
            "Occurrence {OccurrenceId} sealed; appended {Count} teacher-client act(s).",
            occurrence.OccurrenceId, actingSides.Count * clientSides.Count);
    }

    private sealed record OccurrenceSealedPayload(ActOccurrenceId OccurrenceId, TenantId? TenantId, DateTimeOffset OccurredAtUtc);
}
