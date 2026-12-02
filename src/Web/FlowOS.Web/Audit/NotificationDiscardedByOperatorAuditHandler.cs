// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Audit;

// DEC-305 / DEC-306 (#7559) — «Відкинути» goes to the operator audit with the operator's reason. The Notifications module cannot
// stage a row in the Platform trail inside its own transaction, so the event carries both (OperatorAuditBridgeHandler).
internal sealed class NotificationDiscardedByOperatorAuditHandler : OperatorAuditBridgeHandler
{
    public NotificationDiscardedByOperatorAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(NotificationDiscardedByOperator).FullName!;

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        return e?.NotificationId is null
            ? null
            : new BridgedChange(
                e.OperatorId?.Value, OperatorAuditActions.NotificationDiscard, OperatorAuditSubjectKind.NotificationRequest,
                e.NotificationId.Value, e.Reason);
    }

    private sealed record Payload(GuidValue? NotificationId, GuidValue? OperatorId, string? Reason);
}
