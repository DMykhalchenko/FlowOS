// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Web.LearningPaths;

// D20-L3 (#7392): a sealed class closes the plan step that waits for its discipline, for every student who was present.
//
// In the Web layer for the reason OccurrenceSealedMasteryHandler is: LearningPaths must not reference Attendance or CRM, and Web is the
// composition root. The step is closed by the command, which is idempotent per class (StepProgress.CompletedByOccurrenceId), so the outbox's
// at-least-once delivery never walks a plan one step further.
public sealed class OccurrenceSealedPlanStepHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public OccurrenceSealedPlanStepHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(FlowOS.Modules.Attendance.Domain.Events.OccurrenceSealed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<OccurrenceSealedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.occurrence_sealed_unreadable");

        using var scope = _scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;

        var occurrence = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(new GetActOccurrenceQuery(payload.TenantId, new ActOccurrenceId(payload.OccurrenceId.Value)), cancellationToken)
            .ConfigureAwait(false);
        if (occurrence is null)
            return;

        // A class of several parts credits each distinct practice once (DEC-384), the same set mastery counts.
        var disciplines = occurrence.CreditedDisciplines ?? (string.IsNullOrWhiteSpace(occurrence.Discipline) ? [] : [occurrence.Discipline]);
        if (disciplines.Count == 0)
            return;

        var students = occurrence.Parts
            .Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present && p.Subject is not null)
            .Select(p => p.Subject!.Value)
            .Distinct()
            .ToList();

        var clients = sp.GetRequiredService<IClientRepository>();
        var complete = sp.GetRequiredService<CompleteStepsForAttendanceHandler>();
        foreach (var student in students)
        {
            var actor = new PlatformActorId(student);
            var subjects = new List<EnrollmentSubject> { EnrollmentSubject.OfActor(actor) };
            subjects.AddRange((await clients.GetByLinkedActorAcrossTenantsAsync(actor, cancellationToken).ConfigureAwait(false))
                .Select(c => EnrollmentSubject.OfClient(c.Id.Value)));

            foreach (var discipline in disciplines)
                await complete.HandleAsync(new CompleteStepsForAttendanceCommand(actor, subjects, discipline, payload.OccurrenceId.Value), cancellationToken)
                    .ConfigureAwait(false);
        }
    }

    // TenantId is null for a class with no studio (DEC-364).
    private sealed record OccurrenceSealedPayload(ActOccurrenceId OccurrenceId, TenantId? TenantId);
}
