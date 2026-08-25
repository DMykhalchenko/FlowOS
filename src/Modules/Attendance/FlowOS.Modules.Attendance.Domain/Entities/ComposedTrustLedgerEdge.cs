// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Entities;

// #4385 — the aggregate's durable memory of a TrustEdgeEligibilityRaised edge already offered to
// TrustLedger.AppendActEntry (via the Web-layer TrustEligibilityLedgerComposer), whether it appended
// or was sanction-withheld (e.g. trust.weight_not_configured_for_act). Composed edges are never
// retried: EmitEdgeEligibilities / RaiseEligibilitiesAfterPostSealPresence / ReconcileLedgerEligibilities
// all record here before raising, so PendingLedgerEdges is a pure diff against a monotonic set —
// nothing already offered is offered twice, whichever entry point offered it first.
public sealed class ComposedTrustLedgerEdge
{
    public TrustSubjectRef From { get; private set; }
    public TrustSubjectRef To { get; private set; }
    public ActRole EdgeKind { get; private set; }

    private ComposedTrustLedgerEdge() { }

    public ComposedTrustLedgerEdge(TrustSubjectRef from, TrustSubjectRef to, ActRole edgeKind)
    {
        From = from;
        To = to;
        EdgeKind = edgeKind;
    }
}
