using FlowOS.Web.Presentation;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #7293 — «Посилання на мій профіль» read http://host.containers.internal:5000/p/… because the page built the
// absolute URL from the request origin, while the sitemap, the letters and the Telegram checkout read the
// configured public origin. One resolver now serves all of them.
public sealed class PublicOriginTests
{
    private const string Internal = "http://host.containers.internal:5000";

    private static IConfiguration Config(string? account = null, string? seo = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Account:BaseUrl"] = account,
            ["Seo:BaseUrl"] = seo,
        }).Build();

    [Fact]
    public void Resolve_RequestHostIsInternal_UsesConfiguredPublicOrigin() =>
        Assert.Equal("https://flowos.in.ua", PublicOrigin.Resolve(Config(seo: "https://flowos.in.ua/"), Internal));

    [Fact]
    public void Resolve_AccountBaseUrlWinsOverSeoBaseUrl() =>
        Assert.Equal("https://account.example", PublicOrigin.Resolve(Config(account: "https://account.example", seo: "https://seo.example"), Internal));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Resolve_EmptyAccountBaseUrl_FallsThroughToSeoBaseUrl(string? account) =>
        Assert.Equal("https://seo.example", PublicOrigin.Resolve(Config(account, "https://seo.example"), Internal));

    [Fact]
    public void Resolve_NothingConfigured_UsesRequestOrigin() =>
        Assert.Equal(Internal, PublicOrigin.Resolve(Config(), Internal + "/"));

    [Fact]
    public void Configured_NothingConfigured_IsNull() =>
        Assert.Null(PublicOrigin.Configured(Config("", " ")));
}
