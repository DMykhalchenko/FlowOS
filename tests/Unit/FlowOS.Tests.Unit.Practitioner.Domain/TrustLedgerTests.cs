using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class TrustLedgerTests
{
    private static readonly PlatformActorId Owner = PlatformActorId.New();
    private static readonly TrustSubjectRef Signaller = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly TrustSubjectRef Other = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly WeightConfigVersion Version = new("neutral-v1");

    private static void Append(TrustLedger ledger, decimal baseDelta) =>
        ledger.AppendActEntry(
            TrustActType.SessionCompleted,
            new TrustDelta(baseDelta),
            TrustMultiplier.Neutral(),
            Signaller,
            [Signaller, Other],
            Version);

    [Fact]
    public void Balance_StartsAtZero()
    {
        var ledger = TrustLedger.Open(Owner);

        Assert.Equal(0m, ledger.Balance);
    }

    [Fact]
    public void AppendActEntry_IncreasesBalance()
    {
        var ledger = TrustLedger.Open(Owner);

        Append(ledger, 5m);

        Assert.Equal(5m, ledger.Balance);
    }

    // §2 — signaller must be one of the subjects
    [Fact]
    public void AppendActEntry_SignallerNotInSubjects_Throws()
    {
        var ledger = TrustLedger.Open(Owner);
        var stranger = TrustSubjectRef.From(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m),
                TrustMultiplier.Neutral(), stranger, [Signaller, Other], Version));

        Assert.Equal("trust.signaller_must_be_participant", ex.Message);
    }

    // §2 — a shared act needs at least two distinct subjects
    [Fact]
    public void AppendActEntry_SingleSubject_Throws()
    {
        var ledger = TrustLedger.Open(Owner);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m),
                TrustMultiplier.Neutral(), Signaller, [Signaller], Version));

        Assert.Equal("trust.shared_act_requires_two_participants", ex.Message);
    }

    [Fact]
    public void AppendActEntry_DuplicateSubjectsCountAsOne_Throws()
    {
        var ledger = TrustLedger.Open(Owner);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m),
                TrustMultiplier.Neutral(), Signaller, [Signaller, Signaller], Version));

        Assert.Equal("trust.shared_act_requires_two_participants", ex.Message);
    }

    // DEC-027 — only a neutral multiplier is accepted in M6
    [Fact]
    public void AppendActEntry_NonNeutralMultiplier_Throws()
    {
        var ledger = TrustLedger.Open(Owner);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m),
                default, Signaller, [Signaller, Other], Version));

        Assert.Equal("trust.multiplier_not_neutral", ex.Message);
    }

    // DEC-022 — a default/empty ref (the reserved erasure sentinel) can never be appended as a
    // live subject, even though it bypasses the From() factory.
    [Fact]
    public void AppendActEntry_EmptySubject_Throws()
    {
        var ledger = TrustLedger.Open(Owner);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m),
                TrustMultiplier.Neutral(), Signaller, [Signaller, default(TrustSubjectRef)], Version));

        Assert.Equal("trust.subject_must_be_opaque", ex.Message);
    }

    // DEC-079 / #4030 — the issue's exact repro, and the test whose absence let the ambiguity stand:
    // every floor test here asserted only that Balance is >= 0, which BOTH readings satisfy. Carry and
    // absorb are indistinguishable through Balance alone — you have to ask the ledger what it is
    // carrying. Under absorb (a running floor) each of the five kept acts below would lift the balance;
    // under carry, ruled, they repay the debt first and the balance moves on the sixth.
    [Fact]
    public void AppendActEntry_SignedSumCarriesBelowFloorAndIsRepaidBeforeBalanceMoves()
    {
        var ledger = TrustLedger.Open(Owner);

        for (var i = 0; i < 5; i++) Append(ledger, -1m);

        Assert.Equal(-5m, ledger.SignedSum);
        Assert.Equal(0m, ledger.Balance);

        for (var i = 0; i < 5; i++) Append(ledger, 1m);

        Assert.Equal(0m, ledger.SignedSum);
        Assert.Equal(0m, ledger.Balance);

        Append(ledger, 1m);

        Assert.Equal(1m, ledger.SignedSum);
        Assert.Equal(1m, ledger.Balance);
    }

    // DEC-079 — carry is commutative, which is the whole reason it was ruled over a running floor:
    // OccurredAt is stamped at append time, so entry order is whichever participant reflected first.
    // Both ledgers below hold the same multiset and must score the same; under a running floor
    // (Aggregate(0m, (b, e) => Math.Max(0m, b + e))) they would not:
    //   interleaved  {-1,1,-1,1,2} → 0,1,0,1,3  — clamps once,  ends at 3
    //   front-loaded {-1,-1,1,1,2} → 0,0,1,2,4  — clamps twice, ends at 4
    // Carry gives 2 for both, which is what this asserts.
    [Fact]
    public void Balance_IsIndependentOfTheOrderEntriesWereAppendedIn()
    {
        var interleaved = TrustLedger.Open(Owner);
        foreach (var d in new[] { -1m, 1m, -1m, 1m, 2m }) Append(interleaved, d);

        var frontLoaded = TrustLedger.Open(Owner);
        foreach (var d in new[] { -1m, -1m, 1m, 1m, 2m }) Append(frontLoaded, d);

        Assert.Equal(frontLoaded.SignedSum, interleaved.SignedSum);
        Assert.Equal(frontLoaded.Balance, interleaved.Balance);
        Assert.Equal(2m, interleaved.Balance);
    }

    // §5 — a negative delta cannot drive Довіра below zero (the floor is on Balance; the sum below it
    // is carried, not discharged — see the SignedSum test above and DEC-079)
    [Fact]
    public void AppendActEntry_NegativeDelta_BalanceFloorIsZero()
    {
        var ledger = TrustLedger.Open(Owner);

        Append(ledger, -10m);

        Assert.Equal(0m, ledger.Balance);
    }

    [Fact]
    public void AppendActEntry_NegativeDeltaAfterPositive_BalanceNeverGoesNegative()
    {
        var ledger = TrustLedger.Open(Owner);
        Append(ledger, 3m);

        Append(ledger, -10m);

        Assert.True(ledger.Balance >= 0m, "Balance must never go negative (§5).");
    }

    // §5 — the floor is applied to the AGGREGATE, not per entry. A per-entry floor would silently
    // zero out any negative entry (Max(0, -3) = 0 every time) and leave the balance unchanged by a
    // weakening act; the correct behaviour is that the negative entry still reduces the balance,
    // down to (but not below) zero. Regression for the bug fixed alongside #2723.
    [Fact]
    public void AppendActEntry_NegativeDeltaSmallerThanExistingBalance_ReducesBalance()
    {
        var ledger = TrustLedger.Open(Owner);
        Append(ledger, 10m);

        Append(ledger, -3m);

        Assert.Equal(7m, ledger.Balance);
    }

    // A single entry may itself carry a negative EffectiveDelta — only the aggregated Balance floors
    // at zero, per TrustDelta's own contract ("a single delta may be negative").
    [Fact]
    public void TrustLedgerEntry_EffectiveDelta_MayBeNegative()
    {
        var ledger = TrustLedger.Open(Owner);

        Append(ledger, -4m);

        Assert.Equal(-4m, Assert.Single(ledger.Entries).EffectiveDelta);
    }

    // §6 — acts accumulate; nothing is removed
    [Fact]
    public void AppendActEntry_MultipleActs_BalanceAccumulates()
    {
        var ledger = TrustLedger.Open(Owner);

        Append(ledger, 5m);
        Append(ledger, 2m);

        Assert.Equal(7m, ledger.Balance);
    }

    // DEC-027 forward-only — every entry freezes a non-empty WeightVersion; entries priced under
    // the same version share it (no re-price path exists; entries are immutable records).
    [Fact]
    public void AppendActEntry_PinsNonEmptyWeightVersionOnEveryEntry()
    {
        var ledger = TrustLedger.Open(Owner);

        Append(ledger, 5m);
        Append(ledger, 2m);

        Assert.All(ledger.Entries, e => Assert.Equal(Version, e.WeightVersion));
        Assert.All(ledger.Entries, e => Assert.False(string.IsNullOrEmpty(e.WeightVersion.Value)));
    }

    // Raised once; carries only the owner's TrustDelta + WeightConfigVersion — no foreign subject ref
    // (the event type has no TrustSubjectRef field, so privacy is compile-enforced).
    [Fact]
    public void AppendActEntry_EmitsActEntryAppended_WithOwnerDeltaAndWeightVersion()
    {
        var ledger = TrustLedger.Open(Owner);

        Append(ledger, 5m);

        var evt = Assert.Single(ledger.DomainEvents.OfType<ActEntryAppended>());
        Assert.Equal(Owner, evt.Actor);
        Assert.Equal(5m, evt.EffectiveDelta.Value);
        Assert.Equal(Version, evt.WeightVersion);
    }

    // D1 carried forward: every append emits exactly one ActEntryAppended and nothing else —
    // no system-emitted milestone transition (invariant 3).
    [Fact]
    public void AppendActEntry_AcrossSequence_RaisesOnlyActEntryAppended()
    {
        var ledger = TrustLedger.Open(Owner);

        for (var i = 0; i < 6; i++)
            Append(ledger, 50m);

        Assert.Equal(6, ledger.DomainEvents.Count);
        Assert.All(ledger.DomainEvents, e => Assert.IsType<ActEntryAppended>(e));
    }

    // DEC-050 (the tag; its glow half is DEC-077's) — an optional per-discipline tag (name only) is recorded on the entry; it is the
    // grouping key for the per-discipline glow channel. Stored verbatim (trimmed); the
    // DisciplineElement cluster is resolved at read time, not persisted here.
    [Fact]
    public void AppendActEntry_WithDiscipline_TagsTheEntryTrimmed()
    {
        var ledger = TrustLedger.Open(Owner);

        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m),
            TrustMultiplier.Neutral(), Signaller, [Signaller, Other], Version, "  Vinyasa  ");

        Assert.Equal("Vinyasa", Assert.Single(ledger.Entries).DisciplineName);
    }

    // Non-discipline acts (and the default call) leave the tag null.
    [Fact]
    public void AppendActEntry_WithoutDiscipline_LeavesTagNull()
    {
        var ledger = TrustLedger.Open(Owner);

        Append(ledger, 5m);

        Assert.Null(Assert.Single(ledger.Entries).DisciplineName);
    }

    // A blank/whitespace discipline normalises to null — no empty tags pollute the glow grouping.
    [Fact]
    public void AppendActEntry_BlankDiscipline_NormalisesToNull()
    {
        var ledger = TrustLedger.Open(Owner);

        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m),
            TrustMultiplier.Neutral(), Signaller, [Signaller, Other], Version, "   ");

        Assert.Null(Assert.Single(ledger.Entries).DisciplineName);
    }

    // DEC-041 — an entry records the role the subject held + the nature-matched edge kind of the
    // originating act; these are the grouping keys for the per-role projection (§7).
    [Fact]
    public void AppendActEntry_WithRoleAndEdgeKind_TagsTheEntry()
    {
        var ledger = TrustLedger.Open(Owner);

        ledger.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(5m),
            TrustMultiplier.Neutral(), Signaller, [Signaller, Other], Version,
            role: ActRole.Teacher, edgeKind: TrustEdgeKind.Knowledge);

        var entry = Assert.Single(ledger.Entries);
        Assert.Equal(ActRole.Teacher, entry.Role);
        Assert.Equal(TrustEdgeKind.Knowledge, entry.EdgeKind);
    }

    // Default append (M6 has no role data until M7 emits acts) leaves both null.
    [Fact]
    public void AppendActEntry_WithoutRole_LeavesRoleAndEdgeNull()
    {
        var ledger = TrustLedger.Open(Owner);

        Append(ledger, 5m);

        var entry = Assert.Single(ledger.Entries);
        Assert.Null(entry.Role);
        Assert.Null(entry.EdgeKind);
    }
}
