// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Web.Audit;

namespace FlowOS.Web.Privacy;

// DEC-326 / DEC-306 (#7594): a person who withdraws their own request leaves an entry in the trail — the actor of it IS that person. The
// reason is fixed: nothing a person types goes to the operator audit.
internal sealed class PrivacyRequestCancelledAuditHandler : OperatorAuditBridgeHandler
{
    public PrivacyRequestCancelledAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequestCancelled).FullName!;

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        return e?.ActorId is null || e.RequestId is null
            ? null
            : new BridgedChange(
                e.ActorId.Value, OperatorAuditActions.PrivacyCancel, OperatorAuditSubjectKind.PrivacyRequest,
                e.RequestId.Value, "withdrawn by the person");
    }

    private sealed record Payload(GuidValue? ActorId, GuidValue? RequestId);
}
