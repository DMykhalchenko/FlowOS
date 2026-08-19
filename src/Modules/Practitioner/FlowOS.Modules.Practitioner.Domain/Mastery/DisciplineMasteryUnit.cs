// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Mastery;

// One actor's accumulated mastery in one discipline. Mutable (unlike TrustLedgerEntry, which is an
// immutable ledger fact) because mastery is a running total, not an append-only record of acts.
public sealed class DisciplineMasteryUnit
{
    public string DisciplineName { get; private set; } = string.Empty;

    public int Units { get; private set; }

    public DateTimeOffset GrantedAt { get; private set; }

    public DateTimeOffset LastIncrementedAt { get; private set; }

    private DisciplineMasteryUnit() { }

    internal DisciplineMasteryUnit(string disciplineName, int units, DateTimeOffset grantedAt)
    {
        DisciplineName = disciplineName;
        Units = units;
        GrantedAt = grantedAt;
        LastIncrementedAt = grantedAt;
    }

    internal void Increment(DateTimeOffset at)
    {
        Units += 1;
        LastIncrementedAt = at;
    }
}
