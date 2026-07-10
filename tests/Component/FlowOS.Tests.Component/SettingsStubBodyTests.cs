using FlowOS.Web.Components.Shared.Settings;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class SettingsStubBodyTests : FlowOSTestContext
{
    [Fact]
    public void NoMessage_RendersGenericUnderDevelopmentCopy()
    {
        var cut = Render<SettingsStubBody>(parameters => parameters
            .Add(p => p.Title, "Підписка"));

        Assert.Contains("under development", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WithMessage_OverridesTheGenericCopy()
    {
        var cut = Render<SettingsStubBody>(parameters => parameters
            .Add(p => p.Title, "Підписка")
            .Add(p => p.Message, "Paid plans haven't launched yet."));

        Assert.Contains("Paid plans haven't launched yet.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("under development", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Title_IsUsedAsTheRegionAccessibleLabel()
    {
        var cut = Render<SettingsStubBody>(parameters => parameters
            .Add(p => p.Title, "Підписка"));

        Assert.Equal("Підписка", cut.Find("section.settings-stub").GetAttribute("aria-label"));
    }
}
