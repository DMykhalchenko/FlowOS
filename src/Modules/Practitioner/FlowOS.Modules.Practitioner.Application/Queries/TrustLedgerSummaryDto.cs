// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// §7 Privacy: raw entry list is never exposed. Only aggregated signals.
public sealed record TrustLedgerSummaryDto(
    Guid Id,
    Guid ActorId,
    decimal Balance,
    int EntryCount,
    // The unfloored total (#4030), and NULL unless this DTO was built for the ledger's own owner.
    //
    // Nullable rather than always-populated because this type is reachable across actors: the
    // reflection flow resolves the SUBJECT's ledger from the signalling student's circuit — a
    // GetTrustLedgerQuery, an OpenTrustLedgerCommand and an AppendActEntryCommand, all for someone
    // else's actor id (TrustReflectionClient). Those three discard the result today, so nothing leaked;
    // but "self-only" was then a property of one `await` that ignores what it returns, not of the type.
    // Whoever next renders "your reflection moved their trust" would surface a teacher's debt to a
    // student, and neither the DTO nor a test would object. With this null, the cross-actor paths
    // structurally cannot carry the number — the worst a misuse produces is an absent value.
    //
    // Balance is the number §5 floors and stays populated everywhere; this is what the OWNER needs in
    // order to see why it is not moving (DEC-079, invariant 7).
    decimal? SignedSum)
{
    // Cross-actor safe: no owner view. The default for every path that is not provably the owner's.
    public static TrustLedgerSummaryDto From(TrustLedger ledger, int entryCount) =>
        new(ledger.Id.Value,
            ledger.ActorId.Value,
            ledger.Balance,
            entryCount,
            null);

    // Owner view — call only where the actor id came from the CALLER'S OWN CLAIMS. Today that is
    // TrustLedgerClient.GetOwnLedgerAsync alone, behind /api/practitioner/trust (DEC-035/DEC-037).
    public static TrustLedgerSummaryDto ForOwner(TrustLedger ledger, int entryCount) =>
        From(ledger, entryCount) with { SignedSum = ledger.SignedSum };
}
