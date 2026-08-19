// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// DEC-041 / act-and-presence §7 — one per (role, edge-kind) group of the actor's ledger entries:
// "trust earned as teacher (knowledge)", "as student (space)", etc. A read projection, self-only.
public sealed record RoleTrustBreakdown(
    ActRole Role,
    TrustEdgeKind? EdgeKind,
    decimal Trust,
    int ActCount);
