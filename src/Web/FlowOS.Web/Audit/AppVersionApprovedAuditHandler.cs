// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Audit;

// #13021 — the app lives in DeveloperPlatform's context, so the entry is written from its event (ADR-0022).
internal sealed class AppVersionApprovedAuditHandler : OperatorAuditBridgeHandler
{
    public AppVersionApprovedAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(AppSubmissionApproved).FullName!;

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        return e?.AppId is null
            ? null
            : new BridgedChange(
                e.OperatorId?.Value, OperatorAuditActions.AppsVersionApprove, OperatorAuditSubjectKind.App, e.AppId.Value, e.Reason);
    }

    private sealed record Payload(GuidValue? AppId, GuidValue? OperatorId, string? Reason);
}
