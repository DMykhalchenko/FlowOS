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

    // The acquirer is three seams, and a half-swapped set signs with one and validates the other's
    // callbacks — so the selection must carry all three, not only the request signer.
    [Fact]
    public void SelectionCarriesTheWholeAcquirer()
    {
        using var sp = Resolve(new() { ["PlatformBilling:Provider"] = "liqpay" });

        Assert.IsType<LiqPayBillingProvider>(sp.GetRequiredService<IBillingProvider>());
        Assert.IsType<LiqPayBillingSignatureVerifier>(sp.GetRequiredService<IBillingSignatureVerifier>());
        Assert.IsType<LiqPayBillingHttpTransport>(sp.GetRequiredService<IBillingHttpTransport>());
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

    // The whole point of #5031: a second acquirer that is named but not registered must refuse to boot. If
    // this test ever passes by resolving LiqPay, the selection has become decoration.
    [Fact]
    public void UnregisteredName_RefusesToBoot_RatherThanFallingBackToTheDefault()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Resolve(new()
        {
            ["PlatformBilling:Provider"] = "monobank",
            ["PlatformBilling:LiqPayPublicKey"] = "public",
            ["PlatformBilling:LiqPayPrivateKey"] = "private",
        }));

        Assert.Equal("platform.billing.provider_not_supported", error.Message);
    }
}
