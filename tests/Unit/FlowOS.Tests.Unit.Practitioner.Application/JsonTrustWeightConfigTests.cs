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
}
