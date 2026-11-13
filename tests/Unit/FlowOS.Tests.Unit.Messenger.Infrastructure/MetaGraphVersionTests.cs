using FlowOS.Modules.Messenger.Infrastructure;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

public sealed class MetaGraphVersionTests
{
    // Meta retires a Graph API version two years after its successor ships and silently upgrades callers of an expired one (v19.0 expired
    // 2026-05-21 while this repo still called it «current»). This turns that date into a red build 90 days ahead: bump
    // MetaAppOptions.DefaultGraphApiVersion and its expiry from developers.facebook.com/docs/graph-api/changelog/versions, never just the date.
    [Fact]
    public void DefaultGraphApiVersion_IsNotWithinNinetyDaysOfItsExpiry()
    {
        var today = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
        var deadline = MetaAppOptions.DefaultGraphApiVersionExpiresOn.AddDays(-90);

        Assert.True(
            today < deadline,
            $"Graph API {MetaAppOptions.DefaultGraphApiVersion} expires {MetaAppOptions.DefaultGraphApiVersionExpiresOn:yyyy-MM-dd}; " +
            "move MetaAppOptions to the current version (and re-read its expiry in the Meta changelog).");
    }

    [Fact]
    public void GraphApiBaseUrlAndDialogUrl_FollowTheConfiguredVersion()
    {
        var options = new MetaAppOptions { GraphApiVersion = "v30.0" };

        Assert.Equal("https://graph.facebook.com/v30.0", options.GraphApiBaseUrl);
        Assert.Equal("https://www.facebook.com/v30.0/dialog/oauth", options.DialogBaseUrl);
    }

    [Fact]
    public void ExplicitGraphApiBaseUrl_StillWins()
    {
        var options = new MetaAppOptions { GraphApiBaseUrl = "https://proxy.test/graph" };

        Assert.Equal("https://proxy.test/graph", options.GraphApiBaseUrl);
    }

    [Fact]
    public void Default_IsNoLongerTheExpiredV19()
    {
        Assert.DoesNotContain("v19.0", new MetaAppOptions().GraphApiBaseUrl, StringComparison.Ordinal);
    }
}
