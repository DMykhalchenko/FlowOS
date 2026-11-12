using System.Web;
using FlowOS.Modules.Messenger.Infrastructure;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// Meta v2 L2 (#10243) — which dialog the space's «Facebook та Instagram» connect opens.
public sealed class MetaBusinessLoginDialogTests
{
    private const string Redirect = "https://flowos.example/connect/meta/callback";

    [Fact]
    public void BuildUrl_WithAConfiguration_SendsConfigIdForACodeAndNoScope()
    {
        var url = new Uri(MetaBusinessLoginDialog.BuildUrl(Options("cfg-123"), Redirect, "state-1"));
        var query = HttpUtility.ParseQueryString(url.Query);

        Assert.Equal("https://www.facebook.com/v25.0/dialog/oauth", url.GetLeftPart(UriPartial.Path));
        Assert.Equal("cfg-123", query["config_id"]);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("true", query["override_default_response_type"]);
        Assert.Null(query["scope"]);
        Assert.Equal("app-id", query["client_id"]);
        Assert.Equal(Redirect, query["redirect_uri"]);
        Assert.Equal("state-1", query["state"]);
    }

    // The control: without a configuration the same call must NOT send config_id, and must ask for business_management — the permission
    // without which a portfolio-owned Page is invisible (#10247).
    [Fact]
    public void BuildUrl_WithoutAConfiguration_FallsBackToAScopeWithBusinessManagement()
    {
        var query = HttpUtility.ParseQueryString(new Uri(MetaBusinessLoginDialog.BuildUrl(Options(""), Redirect, "s")).Query);

        Assert.Null(query["config_id"]);
        Assert.Null(query["override_default_response_type"]);
        Assert.Equal(["pages_show_list", "pages_messaging", "business_management"], query["scope"]!.Split(','));
        Assert.Equal("code", query["response_type"]);
    }

    private static MetaAppOptions Options(string configId) => new() { AppId = "app-id", AppSecret = "secret", BusinessLoginConfigId = configId };
}
