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
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.LearningPaths;

// D20-L3 (#7392): a sealed class closes the plan step that waits for its discipline, for every student who was present.
// D20-L2 (#7396): the same class adds its duration to the hours of every Hours plan that names its discipline.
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

        var slot = await SlotAsync(sp, payload, cancellationToken).ConfigureAwait(false);
        var minutes = ClassMinutes(slot);

        // D52-J4: a step bound to a series closes only by a class of that series; a one-off class carries none.
        var seriesId = slot?.RecurrenceGroupId;

        var clients = sp.GetRequiredService<IClientRepository>();
        var complete = sp.GetRequiredService<CompleteStepsForAttendanceHandler>();
        var recordHours = sp.GetRequiredService<RecordHoursForAttendanceHandler>();
        foreach (var student in students)
        {
            var actor = new PlatformActorId(student);
            var subjects = new List<EnrollmentSubject> { EnrollmentSubject.OfActor(actor) };
            subjects.AddRange((await clients.GetByLinkedActorAcrossTenantsAsync(actor, cancellationToken).ConfigureAwait(false))
                .Select(c => EnrollmentSubject.OfClient(c.Id.Value)));

            foreach (var discipline in disciplines)
                await complete.HandleAsync(new CompleteStepsForAttendanceCommand(actor, subjects, discipline, payload.OccurrenceId.Value, seriesId), cancellationToken)
                    .ConfigureAwait(false);

            // One call per student, not per discipline: a class of two practices adds its minutes once to a plan that names both.
            await recordHours.HandleAsync(new RecordHoursForAttendanceCommand(actor, subjects, disciplines, payload.OccurrenceId.Value, minutes), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private static async Task<ScheduleSlot?> SlotAsync(IServiceProvider sp, OccurrenceSealedPayload payload, CancellationToken cancellationToken)
    {
        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var slotId = new ScheduleSlotId(payload.SlotId.Value);
        return payload.TenantId is { } tenant
            ? await slots.FindAsync(slotId, tenant, cancellationToken).ConfigureAwait(false)
            : await slots.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false);
    }

    // The slot's scheduled length, in whole minutes; 0 (counts nothing) when the slot cannot be read or has no range. A class that ran long is not
    // measured: the plan counts what was scheduled, which is what a teacher promised and a student signed up for.
    private static int ClassMinutes(ScheduleSlot? slot) =>
        slot?.TimeRange is { } range ? (int)Math.Round((range.EndUtc - range.StartUtc).TotalMinutes) : 0;

    // TenantId is null for a class with no studio (DEC-364).
    private sealed record OccurrenceSealedPayload(ActOccurrenceId OccurrenceId, SlotRef SlotId, TenantId? TenantId);

    private sealed record SlotRef(Guid Value);
}
