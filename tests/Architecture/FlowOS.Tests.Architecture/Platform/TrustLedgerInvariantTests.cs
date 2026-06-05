using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Guards TrustLedger constitutional invariants (DEC-017, DEC-023):
/// - balance is derived from the append-only ledger, never stored as a mutable field
/// - TrustLedgerEntry is an immutable sealed record
/// </summary>
public sealed class TrustLedgerInvariantTests
{
    [Fact]
    public void TrustLedger_Balance_MustNotBePublicMutableField()
    {
        var type = typeof(TrustLedger);
        var mutableBalance = type.GetProperties()
            .Where(p => p.Name.Contains("Balance", StringComparison.OrdinalIgnoreCase)
                     && p.CanWrite && p.SetMethod?.IsPublic == true)
            .ToList();

        Assert.True(mutableBalance.Count == 0,
            "TrustLedger.Balance must be derived, not stored as a mutable public field (DEC-017 §7).");
    }

    [Fact]
    public void TrustLedgerEntry_IsImmutableSealedRecord()
    {
        var type = typeof(TrustLedgerEntry);

        Assert.True(type.IsSealed, "TrustLedgerEntry must be sealed.");

        var mutableProperties = type.GetProperties()
            .Where(p => p.CanWrite && p.SetMethod is { IsPublic: true } setter
                     && !setter.ReturnParameter
                               .GetRequiredCustomModifiers()
                               .Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)))
            .ToList();

        Assert.True(mutableProperties.Count == 0,
            $"TrustLedgerEntry must be immutable — no public mutable properties. " +
            $"Found: {string.Join(", ", mutableProperties.Select(p => p.Name))} (DEC-017 §6).");
    }
}
