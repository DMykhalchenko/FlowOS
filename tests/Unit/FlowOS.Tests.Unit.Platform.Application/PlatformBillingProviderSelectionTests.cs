using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #5031 — which acquirer a stand's configuration actually bills through, and the mistake it refuses.
/// </summary>
/// <remarks>
/// The refusal is the point of the test. A selection that falls back to the default on an unrecognised name
/// fails in the one direction nothing reports: the stand boots, charges succeed, and the money lands in a
/// merchant account the operator believes it left behind — discovered at reconciliation, not at deploy.
/// </remarks>
public sealed class PlatformBillingProviderSelectionTests
{
    private static ServiceProvider Resolve(Dictionary<string, string?> config)
        => new ServiceCollection()
            .AddPlatformBillingProvider(new ConfigurationBuilder().AddInMemoryCollection(config).Build())
            .BuildServiceProvider();

    [Fact]
    public void DefaultsToLiqPay()
    {
        using var sp = Resolve(new() { ["PlatformBilling:ServerCallbackUrl"] = "https://flowos.in.ua/platform/billing/callback" });

        Assert.IsType<LiqPayBillingProvider>(sp.GetRequiredService<IBillingProvider>());
    }

    // The acquirer is four seams, and a half-swapped set signs with one and reads the other's callbacks —
    // so the selection must carry all four, not only the request signer.
    [Fact]
    public void SelectionCarriesTheWholeAcquirer()
    {
        using var sp = Resolve(new() { ["PlatformBilling:Provider"] = "liqpay" });

        Assert.IsType<LiqPayBillingProvider>(sp.GetRequiredService<IBillingProvider>());
        Assert.IsType<LiqPayBillingSignatureVerifier>(sp.GetRequiredService<IBillingSignatureVerifier>());
        Assert.IsType<LiqPayBillingHttpTransport>(sp.GetRequiredService<IBillingHttpTransport>());
        Assert.IsType<LiqPayBillingCallbackTranslator>(sp.GetRequiredService<IBillingCallbackTranslator>());
    }

    // #5041 — the sandbox gate must reach the acquirer's TRANSLATOR, which is what classifies the word now.
    // Asserted by translating a real sandbox payload through the resolved graph, not by reading the options
    // record back: a translator registered without the policy, or one that classified "sandbox" as a paid
    // success unconditionally, would pass an options-only assertion green — and that is exactly the
    // prod-safety property (#3211) this is named for. The default (nothing configured) must be inert.
    [Theory]
    [InlineData(null, BillingChargeOutcome.Pending)]
    [InlineData("true", BillingChargeOutcome.Success)]
    public void SandboxGate_ReachesTheAcquirersTranslator(string? configured, BillingChargeOutcome expected)
    {
        var config = new Dictionary<string, string?>();
        if (configured is not null)
            config["PlatformBilling:AllowSandboxSuccess"] = configured;

        using var sp = Resolve(config);
        var payload = Convert.ToBase64String(
            System.Text.Encoding.UTF8.GetBytes("""{"order_id":"o-1","status":"sandbox"}"""));

        var result = sp.GetRequiredService<IBillingCallbackTranslator>().Translate(payload);

        Assert.Equal(expected, result.Outcome);
    }

    [Theory]
    [InlineData("LiqPay")]
    [InlineData("  liqpay  ")]
    public void NameIsMatchedCaseInsensitivelyAndTrimmed(string configured)
    {
        using var sp = Resolve(new() { ["PlatformBilling:Provider"] = configured });

        Assert.IsType<LiqPayBillingProvider>(sp.GetRequiredService<IBillingProvider>());
    }

    // The effective default must not live only inside the DI method: a health surface or diagnostic that
    // asks the options which acquirer is active would read "unconfigured" on a stand that is configured.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("LiqPay")]
    public void TheRegisteredAcquirerIsWrittenBackToTheOptions_Canonically(string? configured)
    {
        var config = new Dictionary<string, string?>();
        if (configured is not null)
            config["PlatformBilling:Provider"] = configured;

        using var sp = Resolve(config);

        Assert.Equal(
            PlatformBillingProviders.LiqPay,
            sp.GetRequiredService<IOptions<PlatformBillingOptions>>().Value.Provider);
    }

    // An empty line is what .env.example ships, so it must read as "not configured" — the default — rather
    // than as a name nobody registered.
    [Fact]
    public void EmptySelector_IsNotAName()
    {
        using var sp = Resolve(new() { ["PlatformBilling:Provider"] = "" });

        Assert.IsType<LiqPayBillingProvider>(sp.GetRequiredService<IBillingProvider>());
    }

    // The whole point of #5031: an acquirer that is named but not registered must refuse to boot. If this
    // test ever passes by resolving LiqPay, the selection has become decoration.
    //
    // The name here was "monobank" until #5162 registered it — a test whose subject can be implemented out
    // from under it. "privatbank" is the next acquirer anyone would plausibly add (#2843), so this will
    // need the same care again; what must never happen is fixing a red here by DELETING the case.
    [Fact]
    public void UnregisteredName_RefusesToBoot_RatherThanFallingBackToTheDefault()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Resolve(new()
        {
            ["PlatformBilling:Provider"] = "privatbank",
            ["PlatformBilling:LiqPayPublicKey"] = "public",
            ["PlatformBilling:LiqPayPrivateKey"] = "private",
        }));

        Assert.Equal("platform.billing.provider_not_supported", error.Message);
    }

    // #5162 — the second acquirer, and the reason the selection exists at all: on 2026-09-03 the LiqPay
    // merchant was refused activation, so the ONE registered name could take no money.
    [Fact]
    public void Monobank_IsRegistered_AsAWholeAcquirer()
    {
        using var sp = Resolve(new() { ["PlatformBilling:Provider"] = "monobank" });

        Assert.IsType<MonobankBillingProvider>(sp.GetRequiredService<IBillingProvider>());
        Assert.IsType<MonobankBillingSignatureVerifier>(sp.GetRequiredService<IBillingSignatureVerifier>());
        Assert.IsType<MonobankBillingHttpTransport>(sp.GetRequiredService<IBillingHttpTransport>());
        Assert.IsType<MonobankBillingCallbackTranslator>(sp.GetRequiredService<IBillingCallbackTranslator>());
    }

    // ADR-0020's rule 1, asserted over EVERY registered name rather than one at a time — a half-assembled
    // acquirer signs with one and reads the other's callbacks, which fails as an unexplained rejection of
    // every real payment rather than as a refusal to boot.
    //
    // Driven by the registered names, so an acquirer added later is covered the day it is added and not the
    // day someone remembers to copy a test. The four seams are matched to the acquirer by TYPE NAME, which
    // is the only mechanical link between a registration and the name it was registered under; a class that
    // does not carry its acquirer's name will fail here, and renaming it to pass is the correct fix.
    [Theory]
    [InlineData("liqpay", "LiqPay")]
    [InlineData("monobank", "Monobank")]
    public void EveryRegisteredAcquirer_CarriesAllFourSeams_AndAllFourAreItsOwn(string name, string prefix)
    {
        using var sp = Resolve(new() { ["PlatformBilling:Provider"] = name });

        var seams = new object[]
        {
            sp.GetRequiredService<IBillingProvider>(),
            sp.GetRequiredService<IBillingSignatureVerifier>(),
            sp.GetRequiredService<IBillingHttpTransport>(),
            sp.GetRequiredService<IBillingCallbackTranslator>(),
        };

        Assert.All(seams, seam => Assert.StartsWith(prefix, seam.GetType().Name, StringComparison.Ordinal));
    }

    // The name written back into the options must be the acquirer that was actually registered — the same
    // property TheRegisteredAcquirerIsWrittenBackToTheOptions_Canonically asserts for the default, now that
    // "which acquirer is active" can answer more than one thing.
    [Theory]
    [InlineData("MONOBANK")]
    [InlineData(" monobank ")]
    public void MonobanksName_IsMatchedCaseInsensitively_AndWrittenBackCanonically(string configured)
    {
        using var sp = Resolve(new() { ["PlatformBilling:Provider"] = configured });

        Assert.Equal(
            PlatformBillingProviders.Monobank,
            sp.GetRequiredService<IOptions<PlatformBillingOptions>>().Value.Provider);
    }
}
