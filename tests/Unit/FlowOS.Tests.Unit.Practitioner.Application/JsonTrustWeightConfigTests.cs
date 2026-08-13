using FlowOS.Modules.Practitioner.Application.Trust;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class JsonTrustWeightConfigTests
{
    private static readonly WeightConfigVersion NeutralV1 = new("neutral-v1");

    private const string Json =
        """{ "weightVersion": "neutral-v1", "multiplier": 1.0, "baseDelta": { "SessionCompleted": 2, "NoShow": -1 } }""";

    [Fact]
    public void FromJson_ResolvesConfiguredBaseDelta()
    {
        var config = JsonTrustWeightConfig.FromJson(Json);

        Assert.True(config.TryResolveBaseDelta(NeutralV1, TrustActType.SessionCompleted, out var delta));
        Assert.Equal(2m, delta.Value);
    }

    [Fact]
    public void TryResolveBaseDelta_UnconfiguredAct_ReturnsFalse()
    {
        var config = JsonTrustWeightConfig.FromJson(Json);

        Assert.False(config.TryResolveBaseDelta(NeutralV1, TrustActType.AttendanceConfirmed, out _));
    }

    [Fact]
    public void TryResolveBaseDelta_VersionMismatch_ReturnsFalse()
    {
        var config = JsonTrustWeightConfig.FromJson(Json);

        Assert.False(config.TryResolveBaseDelta(new WeightConfigVersion("other-v2"), TrustActType.SessionCompleted, out _));
    }

    [Fact]
    public void FromJson_UnknownActType_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => JsonTrustWeightConfig.FromJson(
            """{ "weightVersion": "neutral-v1", "multiplier": 1.0, "baseDelta": { "NotARealAct": 1 } }"""));
    }

    // Enum.TryParse would map a numeric key to an ordinal act — must be rejected, not silently priced.
    [Fact]
    public void FromJson_NumericActKey_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => JsonTrustWeightConfig.FromJson(
            """{ "weightVersion": "neutral-v1", "baseDelta": { "5": 1 } }"""));
    }

    [Fact]
    public void FromJson_MissingWeightVersion_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => JsonTrustWeightConfig.FromJson(
            """{ "baseDelta": { "SessionCompleted": 1 } }"""));
    }

    // The shipped governed file (DEC-030 A) prices the full neutral-phase positive act set at +1;
    // breach acts are intentionally unpriced. Locks parity with the retired in-code placeholder.
    [Fact]
    public void ShippedConfig_PricesEveryNeutralPhaseAct_AndLeavesBreachActsUnpriced()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "config", "trust", "weights.neutral-v1.json");
        var config = JsonTrustWeightConfig.FromJson(File.ReadAllText(path));

        TrustActType[] pricedActs =
        [
            TrustActType.BookingMadeOnTime,
            TrustActType.SessionCompleted,
            TrustActType.AttendanceConfirmed,
            TrustActType.ReviewLeftForSession,
            TrustActType.CancellationWithSufficientNotice,
            TrustActType.PorukaGranted,
            TrustActType.SubstitutionHandledWithNotice,
            TrustActType.ModulePublished,
            TrustActType.ModuleInstalled,
            TrustActType.ModuleDeprecatedWithNotice,
        ];

        Assert.All(pricedActs, act =>
        {
            Assert.True(config.TryResolveBaseDelta(NeutralV1, act, out var delta), $"{act} should be priced");
            Assert.Equal(1m, delta.Value);
        });

        TrustActType[] breachActs =
            [TrustActType.LateCancellation, TrustActType.NoShow, TrustActType.ModuleAbandonedWithoutNotice];

        Assert.All(breachActs, act =>
            Assert.False(config.TryResolveBaseDelta(NeutralV1, act, out _), $"{act} should be unpriced"));
    }

    // DEC-078 (#2743): the four reflection act types are priced as SYMMETRIC PAIRS. Two separate claims,
    // asserted separately on purpose:
    //  - SYMMETRY (this test) — magnitude-free, so it still fails on a one-sided pair after a future
    //    weightVersion reprices the pair to ±2. This is the property the ruling is actually about: the
    //    defect it fixed was configuring only the Strengthened half, which left a student's reflection
    //    able to move a balance in one direction only, and survived from #2723 to #2743 precisely
    //    because nothing compared the two halves against each other.
    //  - the ±1 MAGNITUDE (the neutral-v1 test below) — a fact about this weight version, not about the
    //    rule, so it is pinned where a reprice is supposed to break it.
    [Theory]
    [InlineData(TrustActType.KnowledgeStrengthened, TrustActType.KnowledgeWeakened)]
    [InlineData(TrustActType.SpaceStrengthened, TrustActType.SpaceWeakened)]
    public void ShippedConfig_PricesReflectionActsAsSymmetricPairs(TrustActType strengthened, TrustActType weakened)
    {
        var config = ShippedConfig();

        Assert.True(config.TryResolveBaseDelta(NeutralV1, strengthened, out var up), $"{strengthened} should be priced");
        Assert.True(config.TryResolveBaseDelta(NeutralV1, weakened, out var down), $"{weakened} should be priced");

        Assert.True(up.Value > 0m, $"{strengthened} should be positive, was {up.Value}");
        Assert.Equal(0m, up.Value + down.Value);
    }

    [Fact]
    public void ShippedConfig_PricesReflectionActsAtUnitMagnitude()
    {
        var config = ShippedConfig();

        TrustActType[] reflectionActs =
        [
            TrustActType.KnowledgeStrengthened, TrustActType.KnowledgeWeakened,
            TrustActType.SpaceStrengthened, TrustActType.SpaceWeakened,
        ];

        Assert.All(reflectionActs, act =>
        {
            Assert.True(config.TryResolveBaseDelta(NeutralV1, act, out var delta), $"{act} should be priced");
            Assert.Equal(1m, Math.Abs(delta.Value));
        });
    }

    private static JsonTrustWeightConfig ShippedConfig() =>
        JsonTrustWeightConfig.FromJson(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", "trust", "weights.neutral-v1.json")));
}
