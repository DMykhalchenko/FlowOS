// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Audit;

// ADR-0022 §1 / #5971 — the cross-module half of the operator audit trail.
//
// Legal publish lives in ContentHub and practitioner suspend in Practitioner. Each has its own DbContext, so
// neither can stage a row in the Platform module's trail inside its own transaction, and a module may not
// reference another. What CAN be atomic with the change is the domain event: it commits with the aggregate
// (ADR-0015), carrying the acting operator's id. These handlers — in the composition root, the one place
// allowed to see both modules — turn that event into the trail entry.
//
// The trade-off is stated rather than hidden: the entry appears when the outbox drains, seconds later, not in
// the same instant. A failed change produces no event and so no entry; a committed change always produces
// exactly one (delivery is at-least-once, and the entry is keyed on the outbox message id — see
// OperatorAuditTrail.RecordChangeFromEventAsync).
internal abstract class OperatorAuditBridgeHandler : IOutboxEventHandler
{
    private readonly OperatorAuditTrail _audit;

    protected OperatorAuditBridgeHandler(OperatorAuditTrail audit) => _audit = audit;

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var change = Read(message.Payload)
            ?? throw new InvalidOperationException("outbox.operator_audit_event_unreadable");

        // No operator means nobody to attribute it to: the startup legal-document seeder, or an event raised
        // before the operator was carried. Skipped, not invented — a false entry is worse than none.
        if (change.OperatorId is null)
            return;

        await _audit.RecordChangeFromEventAsync(
            new OperatorContext(PlatformActorId.From(change.OperatorId.Value)),
            change.Action, change.SubjectKind, change.SubjectId, subjectStudioId: null, change.Reason,
            message.Id, message.OccurredAtUtc, cancellationToken).ConfigureAwait(false);
    }

    protected abstract BridgedChange? Read(string payload);

    protected sealed record BridgedChange(
        Guid? OperatorId, string Action, OperatorAuditSubjectKind SubjectKind, Guid SubjectId, string? Reason);

    // Nullable on purpose, against the usual rule: this is a system boundary (JSON off a database row), and
    // the point is to SEE an absent member rather than receive a default for it. System.Text.Json writes a
    // value-object id as {"Value": guid}, hence the wrapper.
    protected sealed record GuidValue(Guid Value);
}

internal sealed class LegalDocumentPublishedAuditHandler : OperatorAuditBridgeHandler
{
    public LegalDocumentPublishedAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => "FlowOS.Modules.ContentHub.Domain.Events.LegalDocumentPublished";

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        return e?.DocumentId is null
            ? null
            : new BridgedChange(
                e.OperatorId?.Value, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument,
                e.DocumentId.Value, Reason: null);
    }

    private sealed record Payload(GuidValue? DocumentId, GuidValue? OperatorId);
}

internal sealed class PractitionerProfileSuspendedAuditHandler : OperatorAuditBridgeHandler
{
    public PractitionerProfileSuspendedAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => "FlowOS.Modules.Practitioner.Domain.Events.PractitionerProfileSuspended";

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        // The subject is the PRACTITIONER (ActorId) the suspension happened to, not the profile row: an
        // operator asking "what was done to this person" filters on the person.
        return e?.ActorId is null
            ? null
            : new BridgedChange(
                e.OperatorId?.Value, OperatorAuditActions.PractitionersSuspend, OperatorAuditSubjectKind.Practitioner,
                e.ActorId.Value, e.ReasonCode);
    }

    private sealed record Payload(GuidValue? ActorId, GuidValue? OperatorId, string? ReasonCode);
}
