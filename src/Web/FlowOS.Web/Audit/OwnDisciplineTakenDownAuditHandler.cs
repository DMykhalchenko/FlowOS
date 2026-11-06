// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Web.Audit;

// D49-D7a / #9546 — an operator took a teacher's own discipline off /p: one audit entry with the reason, written from the event
// (the change lives in the Practitioner module, the trail in Platform — ADR-0022, like the suspend).
internal sealed class OwnDisciplineTakenDownAuditHandler : OperatorAuditBridgeHandler
{
    public OwnDisciplineTakenDownAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(OwnDisciplineTakenDown).FullName!;

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        // The subject is the PERSON the discipline was taken from, like the suspend; the discipline's name goes with the reason.
        return e?.ActorId is null
            ? null
            : new BridgedChange(
                e.OperatorId?.Value, OperatorAuditActions.PractitionersOwnDisciplineTakedown, OperatorAuditSubjectKind.Practitioner,
                e.ActorId.Value, $"«{e.DisciplineName}»: {e.Reason}");
    }

    private sealed record Payload(GuidValue? ActorId, GuidValue? OperatorId, string? DisciplineName, string? Reason);
}
