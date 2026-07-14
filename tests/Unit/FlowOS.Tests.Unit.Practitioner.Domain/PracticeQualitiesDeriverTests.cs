using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class PracticeQualitiesDeriverTests
{
    private static readonly TrustSubjectRef S1 = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly TrustSubjectRef S2 = TrustSubjectRef.From(PlatformActorId.New());
    private static readonly WeightConfigVersion V = new("neutral-v1");

    private static TrustLedgerEntry Entry(decimal delta, string? discipline = null) =>
        new(TrustLedgerEntryId.New(), TrustActType.SessionCompleted,
            delta, 1.0m, [S1, S2], S1, DateTimeOffset.UtcNow, V, discipline);

    [Fact]
    public void SaturationStep_ZeroBalance_ReturnsZero()
    {
        Assert.Equal(0, PracticeQualitiesDeriver.SaturationStep(0m));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.0)]
    [InlineData(2.9)]
    public void Derive_PositiveBalanceBelowFirstThreshold_HasPartialBalance(double balance)
    {
        var result = PracticeQualitiesDeriver.Derive([Entry((decimal)balance, "Hatha")]);
        Assert.True(result[0].HasPartialBalance);
        Assert.Equal(0, result[0].SaturationStep);
    }

    [Fact]
    public void Derive_ZeroDelta_HasPartialBalanceFalse()
    {
        var result = PracticeQualitiesDeriver.Derive([Entry(0m, "Hatha")]);
        Assert.False(result[0].HasPartialBalance);
    }

    [Fact]
    public void Derive_BalanceAtFirstThreshold_HasPartialBalanceFalseAndStepOne()
    {
        var result = PracticeQualitiesDeriver.Derive([Entry(3m, "Hatha")]);
        Assert.False(result[0].HasPartialBalance);
        Assert.Equal(1, result[0].SaturationStep);
    }

    [Theory]
    [InlineData(3.0, 1)]
    [InlineData(10.0, 2)]
    [InlineData(25.0, 3)]
    [InlineData(50.0, 4)]
    [InlineData(100.0, 5)]
    [InlineData(200.0, 5)]
    public void SaturationStep_AtThreshold_ReturnsCorrectStep(double balance, int expected)
    {
        Assert.Equal(expected, PracticeQualitiesDeriver.SaturationStep((decimal)balance));
    }

    [Fact]
    public void GlowStep_ZeroReps_ReturnsZero()
    {
        Assert.Equal(0, PracticeQualitiesDeriver.GlowStep(0));
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(5, 2)]
    [InlineData(10, 3)]
    [InlineData(20, 4)]
    [InlineData(40, 5)]
    [InlineData(100, 5)]
    public void GlowStep_AtThreshold_ReturnsCorrectStep(int reps, int expected)
    {
        Assert.Equal(expected, PracticeQualitiesDeriver.GlowStep(reps));
    }

    [Fact]
    public void Derive_WithMixedDisciplines_GroupsCorrectly()
    {
        var entries = new[]
        {
            Entry(10m, "Vinyasa"),
            Entry(5m,  "Vinyasa"),
            Entry(25m, "Hatha"),
        };

        var result = PracticeQualitiesDeriver.Derive(entries);

        Assert.Equal(2, result.Count);

        var hatha = result.Single(q => q.DisciplineName == "Hatha");
        Assert.Equal(PracticeQualitiesDeriver.SaturationStep(25m), hatha.SaturationStep);
        Assert.Equal(PracticeQualitiesDeriver.GlowStep(1), hatha.GlowStep);

        var vinyasa = result.Single(q => q.DisciplineName == "Vinyasa");
        Assert.Equal(PracticeQualitiesDeriver.SaturationStep(15m), vinyasa.SaturationStep);
        Assert.Equal(PracticeQualitiesDeriver.GlowStep(2), vinyasa.GlowStep);
    }

    [Fact]
    public void Derive_WithNullDisciplineName_Ignored()
    {
        var entries = new[]
        {
            Entry(50m, null),
            Entry(10m, "Yin"),
        };

        var result = PracticeQualitiesDeriver.Derive(entries);

        Assert.Single(result);
        Assert.Equal("Yin", result[0].DisciplineName);
    }

    [Fact]
    public void Derive_SameResultOnRepeatCall()
    {
        var entries = new[] { Entry(10m, "Hatha"), Entry(5m, "Hatha") };

        var first = PracticeQualitiesDeriver.Derive(entries);
        var second = PracticeQualitiesDeriver.Derive(entries);

        Assert.Equal(first[0].SaturationStep, second[0].SaturationStep);
        Assert.Equal(first[0].GlowStep, second[0].GlowStep);
    }

    // §5 — per-discipline balance floors at zero on the GROUP aggregate, not per entry (a per-entry
    // floor would hide a negative entry's effect entirely).
    [Fact]
    public void Derive_NegativeEntrySmallerThanGroupBalance_ReducesGroupBalance()
    {
        var entries = new[] { Entry(10m, "Hatha"), Entry(-3m, "Hatha") };

        var result = PracticeQualitiesDeriver.Derive(entries);

        Assert.Equal(1, result[0].SaturationStep); // balance 7 → still step 1 (threshold 3), not step 0 or unaffected by the negative entry
    }
}
