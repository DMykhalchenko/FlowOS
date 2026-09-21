// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Audit;

internal sealed class PractitionerProfileSuspendedAuditHandler : OperatorAuditBridgeHandler
{
    public PractitionerProfileSuspendedAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(PractitionerProfileSuspended).FullName!;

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
