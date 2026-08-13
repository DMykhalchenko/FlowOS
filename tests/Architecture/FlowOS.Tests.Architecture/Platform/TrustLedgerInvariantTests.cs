using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Guards TrustLedger constitutional invariants (DEC-017, DEC-023):
/// - balance is derived from the append-only ledger, never stored as a mutable field
/// - TrustLedgerEntry is an immutable sealed record
/// </summary>
public sealed class TrustLedgerInvariantTests
{
    // #4030 — SignedSum joins Balance here. Both are running totals over the same append-only entry
    // stream, and blueprint irreversibility flag 5 ("no persisted balance column — never add one")
    // covers a signed one just as much: a stored total is a second source of truth for an immutable
    // log. The EF `b.Ignore(…)` lines are a mapping directive, not enforcement — they would not fail a
    // build if someone added `public decimal SignedSum { get; set; }` backed by a column for caching.
    // This is the check that would, so the declared rule is executable rather than merely written down.
    [Theory]
    [InlineData("Balance")]
    [InlineData("SignedSum")]
    public void TrustLedger_DerivedTotals_MustNotBePublicMutableFields(string name)
    {
        var type = typeof(TrustLedger);

        // The property must EXIST, or this guard silently protects nothing after a rename.
        var property = type.GetProperty(name);
        Assert.True(property is not null,
            $"TrustLedger.{name} no longer exists — update this guard rather than leaving it vacuous.");

        Assert.False(property!.CanWrite && property.SetMethod?.IsPublic == true,
            $"TrustLedger.{name} must be derived, not stored as a mutable public field (DEC-017 §7, DEC-079).");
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
