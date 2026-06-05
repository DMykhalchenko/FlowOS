namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Guards TrustLedger constitutional invariants (DEC-017, DEC-023):
/// - balance is derived from the append-only ledger, never stored as a mutable field
/// - no background job or system process may emit a trust delta directly
///
/// Tests are activated when TrustLedger aggregate is implemented in Epic #452.
/// See: docs/product/trust-economy.md §Constitutional invariants.
/// </summary>
public sealed class TrustLedgerInvariantTests
{
    // Invariant: TrustLedger must not expose a public mutable Balance property.
    // Activate when FlowOS.Modules.Practitioner.Domain is available.
    //
    // [Fact]
    // public void TrustLedger_Balance_MustNotBePublicMutableField()
    // {
    //     var type = typeof(TrustLedger);
    //     var mutableBalance = type.GetProperties()
    //         .Where(p => p.Name.Contains("Balance", StringComparison.OrdinalIgnoreCase)
    //                  && p.CanWrite && p.SetMethod?.IsPublic == true)
    //         .ToList();
    //     Assert.True(mutableBalance.Count == 0,
    //         "TrustLedger.Balance must be derived, not stored as a mutable field (DEC-017).");
    // }

    // Invariant: TrustLedger entries must be append-only — no Delete or Update methods.
    // Activate when TrustLedgerEntry is available.
    //
    // [Fact]
    // public void TrustLedgerEntry_IsImmutableRecord()
    // {
    //     var type = typeof(TrustLedgerEntry);
    //     Assert.True(type.IsValueType || /* record check */ ...,
    //         "TrustLedgerEntry must be immutable (sealed record or readonly record struct).");
    // }

    [Fact(Skip = "Placeholder — activate when TrustLedger aggregate is implemented in Epic #452")]
    public void Placeholder_TrustLedgerInvariants_PendingImplementation()
    {
        // Remove this placeholder and uncomment the tests above once
        // FlowOS.Modules.Practitioner.Domain.TrustLedger exists.
    }
}
