// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// DEC-041 / act-and-presence §6 — the nature-matched kind of the trust edge the act moved along.
// Knowledge = student↔teacher (was the practice real/valuable); Space = student↔host or
// teacher↔host (clean, safe, conditions honoured). Non-PII, forward-only attribute on
// TrustLedgerEntry, grouped alongside ActRole by the per-role projection.
public enum TrustEdgeKind
{
    Knowledge,
    Space,
}
