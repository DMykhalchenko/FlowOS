// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Audit;

// #13021 — the developer account lives in DeveloperPlatform's context, so the entry is written from its event (ADR-0022).
// The developer's own suspension and return carry no operator and are skipped by the bridge.
internal sealed class DeveloperReinstatedAuditHandler : OperatorAuditBridgeHandler
{
    public DeveloperReinstatedAuditHandler(OperatorAuditTrail audit) : base(audit) { }

    public override string EventType => typeof(DeveloperAccountReinstated).FullName!;

    protected override BridgedChange? Read(string payload)
    {
        var e = JsonSerializer.Deserialize<Payload>(payload);
        return e?.AccountId is null
            ? null
            : new BridgedChange(
                e.OperatorId?.Value, OperatorAuditActions.DevelopersReinstate, OperatorAuditSubjectKind.Developer,
                e.AccountId.Value, e.Reason);
    }

    private sealed record Payload(GuidValue? AccountId, GuidValue? OperatorId, string? Reason);
}
