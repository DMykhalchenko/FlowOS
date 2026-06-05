using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class TrustLedgerTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly PlatformActorId OtherActor = PlatformActorId.New();
    private static readonly TrustActWeights Weights = TrustActWeights.Placeholder();

    // §1 — balance changes only through RecordAct
    [Fact]
    public void Balance_StartsAtZero()
    {
        var ledger = TrustLedger.Open(Actor);

        Assert.Equal(0m, ledger.Balance);
    }

    [Fact]
    public void RecordAct_IncreasesBalance()
    {
        var ledger = TrustLedger.Open(Actor);

        ledger.RecordAct(TrustActType.SessionCompleted, 5m, 1.0m, Actor,
            [Actor, OtherActor], Weights);

        Assert.Equal(5m, ledger.Balance);
    }

    // §2 — signaller must be participant
    [Fact]
    public void RecordAct_SignallerNotInParticipants_Throws()
    {
        var ledger = TrustLedger.Open(Actor);
        var stranger = PlatformActorId.New();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ledger.RecordAct(TrustActType.SessionCompleted, 5m, 1.0m, stranger,
                [Actor, OtherActor], Weights));

        Assert.Equal("trust.signaller_must_be_participant", ex.Message);
    }

    // §2 — shared act requires at least two participants
    [Fact]
    public void RecordAct_SingleParticipant_Throws()
    {
        var ledger = TrustLedger.Open(Actor);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ledger.RecordAct(TrustActType.SessionCompleted, 5m, 1.0m, Actor,
                [Actor], Weights));

        Assert.Equal("trust.shared_act_requires_two_participants", ex.Message);
    }

    // §5 — non-negative floor: negative delta absorbed to zero
    [Fact]
    public void RecordAct_NegativeDelta_BalanceFloorIsZero()
    {
        var ledger = TrustLedger.Open(Actor);

        ledger.RecordAct(TrustActType.NoShow, -10m, 1.0m, OtherActor,
            [Actor, OtherActor], Weights);

        Assert.Equal(0m, ledger.Balance);
    }

    [Fact]
    public void RecordAct_NegativeDeltaAfterPositive_BalanceNotGoesNegative()
    {
        var ledger = TrustLedger.Open(Actor);
        ledger.RecordAct(TrustActType.SessionCompleted, 3m, 1.0m, Actor,
            [Actor, OtherActor], Weights);

        ledger.RecordAct(TrustActType.LateCancellation, -10m, 1.0m, OtherActor,
            [Actor, OtherActor], Weights);

        Assert.True(ledger.Balance >= 0m, "Balance must never go negative (§5).");
    }

    // §6 — immutable ledger: acts accumulate, nothing is removed
    [Fact]
    public void RecordAct_MultipleActs_BalanceAccumulates()
    {
        var ledger = TrustLedger.Open(Actor);

        ledger.RecordAct(TrustActType.SessionCompleted, 5m, 1.0m, Actor,
            [Actor, OtherActor], Weights);
        ledger.RecordAct(TrustActType.ReviewLeftForSession, 2m, 1.0m, OtherActor,
            [Actor, OtherActor], Weights);

        Assert.Equal(7m, ledger.Balance);
    }

    // §1 — multiplier cannot be zero
    [Fact]
    public void RecordAct_ZeroMultiplier_Throws()
    {
        var ledger = TrustLedger.Open(Actor);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ledger.RecordAct(TrustActType.SessionCompleted, 5m, 0m, Actor,
                [Actor, OtherActor], Weights));

        Assert.Equal("trust.multiplier_cannot_be_zero", ex.Message);
    }

    // Altruism multiplier applies correctly
    [Fact]
    public void RecordAct_AltruismMultiplier_IncreasesBalanceProperly()
    {
        var ledger = TrustLedger.Open(Actor);

        ledger.RecordAct(TrustActType.PorukaGranted, 5m, 2.5m, Actor,
            [Actor, OtherActor], Weights);

        Assert.Equal(12.5m, ledger.Balance);
    }

    // Deception multiplier (negative delta + multiplier > 1) still floors at zero
    [Fact]
    public void RecordAct_DeceptionMultiplier_BalanceFloorIsZero()
    {
        var ledger = TrustLedger.Open(Actor);

        ledger.RecordAct(TrustActType.LateCancellation, -5m, 2.0m, OtherActor,
            [Actor, OtherActor], Weights);

        Assert.Equal(0m, ledger.Balance);
    }

    // ActRecorded event emitted
    [Fact]
    public void RecordAct_EmitsActRecordedEvent()
    {
        var ledger = TrustLedger.Open(Actor);

        ledger.RecordAct(TrustActType.SessionCompleted, 5m, 1.0m, Actor,
            [Actor, OtherActor], Weights);

        var evt = Assert.Single(ledger.DomainEvents.OfType<ActRecorded>());
        Assert.Equal(TrustActType.SessionCompleted, evt.ActType);
        Assert.Equal(5m, evt.EffectiveDelta);
    }

    // Milestone threshold crossing fires MilestoneReached
    [Fact]
    public void RecordAct_CrossesMilestoneThreshold_EmitsMilestoneReached()
    {
        var ledger = TrustLedger.Open(Actor);

        // Учень threshold = 10 in Placeholder weights
        ledger.RecordAct(TrustActType.SessionCompleted, 10m, 1.0m, Actor,
            [Actor, OtherActor], Weights);

        Assert.Contains(ledger.DomainEvents.OfType<MilestoneReached>(),
            e => e.Milestone == TrustMilestone.Учень);
        Assert.Equal(TrustMilestone.Учень, ledger.CurrentMilestone);
    }

    [Fact]
    public void RecordAct_BelowMilestoneThreshold_NoMilestoneEvent()
    {
        var ledger = TrustLedger.Open(Actor);

        ledger.RecordAct(TrustActType.SessionCompleted, 5m, 1.0m, Actor,
            [Actor, OtherActor], Weights);

        Assert.Empty(ledger.DomainEvents.OfType<MilestoneReached>());
        Assert.Equal(TrustMilestone.Намір, ledger.CurrentMilestone);
    }
}
