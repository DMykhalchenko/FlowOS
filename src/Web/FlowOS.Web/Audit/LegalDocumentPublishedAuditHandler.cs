// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Audit;

internal sealed class LegalDocumentPublishedAuditHandler : OperatorAuditBridgeHandler
{
    public LegalDocumentPublishedAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(LegalDocumentPublished).FullName!;

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        return e?.DocumentId is null
            ? null
            : new BridgedChange(
                e.OperatorId?.Value, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument,
                e.DocumentId.Value, e.Reason);
    }

    private sealed record Payload(GuidValue? DocumentId, GuidValue? OperatorId, string? Reason);
}
