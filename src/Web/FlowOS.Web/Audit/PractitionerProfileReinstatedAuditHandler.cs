// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Audit;

// #12075 — the twin of PractitionerProfileSuspendedAuditHandler: the subject is the PRACTITIONER the reinstatement happened to.
internal sealed class PractitionerProfileReinstatedAuditHandler : OperatorAuditBridgeHandler
{
    public PractitionerProfileReinstatedAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(PractitionerProfileReinstated).FullName!;

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        return e?.ActorId is null
            ? null
            : new BridgedChange(
                e.OperatorId?.Value, OperatorAuditActions.PractitionersReinstate, OperatorAuditSubjectKind.Practitioner, e.ActorId.Value, null);
    }

    private sealed record Payload(GuidValue? ActorId, GuidValue? OperatorId);
}
