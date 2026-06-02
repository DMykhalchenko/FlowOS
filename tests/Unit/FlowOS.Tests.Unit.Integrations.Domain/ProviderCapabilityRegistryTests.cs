using FlowOS.Modules.Integrations.Application.Registry;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Registry;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class ProviderCapabilityRegistryTests
{
    private static IProviderCapabilityRegistry CreateRegistry()
        => new ProviderCapabilityRegistry(new StaticIntegrationFeatureFlags());

    [Fact]
    public void GetEnabledProviders_ReturnsGoogleAndMeta()
    {
        var registry = CreateRegistry();
        var providers = registry.GetEnabledProviders();

        Assert.Contains(ExternalProvider.Google, providers);
        Assert.Contains(ExternalProvider.Meta, providers);
    }

    [Fact]
    public void IsCapabilityEnabled_GoogleCalendarSync_ReturnsTrue()
        => Assert.True(CreateRegistry().IsCapabilityEnabled(ExternalProvider.Google, ExternalCapability.CalendarSync));

    [Fact]
    public void IsCapabilityEnabled_GoogleAdsConversion_ReturnsFalse_DomainMismatch()
        => Assert.False(CreateRegistry().IsCapabilityEnabled(ExternalProvider.Google, ExternalCapability.AdsConversion));

    [Fact]
    public void IsCapabilityEnabled_MetaAnalytics_ReturnsFalse_NotInDomainOrFlags()
        => Assert.False(CreateRegistry().IsCapabilityEnabled(ExternalProvider.Meta, ExternalCapability.Analytics));

    [Fact]
    public void GetEnabledCapabilities_Google_DoesNotContainSdkSpecificCapabilities()
    {
        var caps = CreateRegistry().GetEnabledCapabilities(ExternalProvider.Google);
        Assert.DoesNotContain(ExternalCapability.AdsConversion, caps);
        Assert.DoesNotContain(ExternalCapability.Messaging, caps);
    }
}
