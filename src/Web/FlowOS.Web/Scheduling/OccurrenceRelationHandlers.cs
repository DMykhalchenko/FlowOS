// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Events;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294 — slice 1: the Scheduling side of the person · occurrence read model. In Web because the model's other
// writers (bookings, the queue) take events of other modules and only the composition root may see several. Each handler
// resolves what is Scheduling's own (the instructor's account, the slot's start) and hands the module ids and flags.
// Every one is idempotent: the outbox delivers at least once.

// Who leads a class is read from the class as it is now (OccurrenceRelationHandler, SyncOccurrenceLeadersCommand), so the four events
// that can change it — a class published, an instructor put on it, a practitioner claiming it, an instructor's account linked or
// unlinked — only say WHICH class to re-read, and a retried older one cannot put an old leader back.
public sealed class ScheduleCreatedOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public ScheduleCreatedOccurrenceRelationHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(ScheduleCreated).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        _relations.HandleAsync(new SyncOccurrenceLeadersCommand(OccurrenceRelationPayload.SlotOf(message)), cancellationToken);
}

public sealed class ScheduleUpdatedOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public ScheduleUpdatedOccurrenceRelationHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(ScheduleUpdated).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        _relations.HandleAsync(new RefreshOccurrenceStartCommand(OccurrenceRelationPayload.SlotOf(message)), cancellationToken);
}

// A cancelled class relates nobody to anything; a booking's own cancellation is a separate event and finds nothing left to clear.
public sealed class ClassCancelledOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public ClassCancelledOccurrenceRelationHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(ClassCancelled).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        _relations.HandleAsync(new RemoveOccurrenceRelationsCommand(OccurrenceRelationPayload.SlotOf(message)), cancellationToken);
}

public sealed class SlotInstructorAssignedOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public SlotInstructorAssignedOccurrenceRelationHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(SlotInstructorAssigned).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        _relations.HandleAsync(new SyncOccurrenceLeadersCommand(OccurrenceRelationPayload.SlotOf(message)), cancellationToken);
}

// A practitioner claiming an open class raises its own event and not SlotInstructorAssigned.
public sealed class SlotClaimedByPractitionerOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public SlotClaimedByPractitionerOccurrenceRelationHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(SlotClaimedByPractitioner).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        _relations.HandleAsync(new SyncOccurrenceLeadersCommand(OccurrenceRelationPayload.SlotOf(message)), cancellationToken);
}

public sealed class InstructorActorLinkedOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public InstructorActorLinkedOccurrenceRelationHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(InstructorActorLinked).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        _relations.HandleAsync(new SyncComingLeadersOfInstructorCommand(OccurrenceRelationPayload.InstructorOf(message)), cancellationToken);
}

public sealed class InstructorActorUnlinkedOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public InstructorActorUnlinkedOccurrenceRelationHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(InstructorActorUnlinked).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        _relations.HandleAsync(new SyncComingLeadersOfInstructorCommand(OccurrenceRelationPayload.InstructorOf(message)), cancellationToken);
}

// The two ids every Scheduling event of this model carries, read the way the outbox wrote them ({"Value": guid}).
internal static class OccurrenceRelationPayload
{
    public static ScheduleSlotId SlotOf(OutboxMessage message) =>
        new((JsonSerializer.Deserialize<WithSlot>(message.Payload) ?? throw new InvalidOperationException("outbox.occurrence_relation_event_unreadable")).SlotId.Value);

    public static StudioInstructorId InstructorOf(OutboxMessage message) =>
        new((JsonSerializer.Deserialize<WithInstructor>(message.Payload) ?? throw new InvalidOperationException("outbox.occurrence_relation_event_unreadable")).InstructorId.Value);

    private sealed record WithSlot(GuidValue SlotId);

    private sealed record WithInstructor(GuidValue InstructorId);

    private sealed record GuidValue(Guid Value);
}

// Two accounts became one: the rows of the retired one move to the survivor (DEC-137).
public sealed class PlatformAccountsMergedOccurrenceRelationHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public PlatformAccountsMergedOccurrenceRelationHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PlatformAccountsMergedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.platform_accounts_merged_unreadable");

        await _relations
            .HandleAsync(new ReassignOccurrenceRelationsOnMergeCommand(payload.SurvivorAccountId, payload.RetiredAccountId), cancellationToken)
            .ConfigureAwait(false);
    }

    // The account ids are plain Guid on the event, so they serialize as bare strings.
    private sealed record PlatformAccountsMergedPayload(Guid SurvivorAccountId, Guid RetiredAccountId);
}

// An erased person is related to nothing. Filtered to AccountDeletion, the signal every erasure handler reads.
public sealed class OccurrenceRelationAccountErasureHandler : IOccurrenceRelationEventHandler
{
    private readonly OccurrenceRelationHandler _relations;

    public OccurrenceRelationAccountErasureHandler(OccurrenceRelationHandler relations) => _relations = relations;

    public string EventType => typeof(PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // A MISSING RequestType would default to ordinal 0 and silently skip a real deletion, so every member is checked.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        await _relations
            .HandleAsync(new EraseOccurrenceRelationsCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
