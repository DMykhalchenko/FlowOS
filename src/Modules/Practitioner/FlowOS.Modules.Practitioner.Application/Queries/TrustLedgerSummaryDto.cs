using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// §7 Privacy: raw entry list is never exposed. Only aggregated signals.
public sealed record TrustLedgerSummaryDto(
    Guid Id,
    Guid ActorId,
    decimal Balance,
    string CurrentMilestone,
    int EntryCount)
{
    public static TrustLedgerSummaryDto From(TrustLedger ledger, int entryCount) =>
        new(ledger.Id.Value,
            ledger.ActorId.Value,
            ledger.Balance,
            ledger.CurrentMilestone.ToString(),
            entryCount);
}
