// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Telegram.Domain.Events;

namespace FlowOS.Web.Audit;

// #5975, action B. The subject is the ACCOUNT whose binding was revoked (ActorId), not the operator who
// revoked it — same convention as PractitionerProfileSuspendedAuditHandler: an operator asking "what was
// done to this person" filters on the person.
internal sealed class PlatformTelegramBindingRevokedAuditHandler : OperatorAuditBridgeHandler
{
    public PlatformTelegramBindingRevokedAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(PlatformTelegramBindingRevoked).FullName!;

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        return e?.ActorId is null || e.OperatorId is null
            ? null
            : new BridgedChange(
                e.OperatorId.Value, OperatorAuditActions.UsersTelegramRevoke, OperatorAuditSubjectKind.User,
                e.ActorId.Value, e.Reason);
    }

    private sealed record Payload(GuidValue? ActorId, string? Reason, GuidValue? OperatorId);
}
