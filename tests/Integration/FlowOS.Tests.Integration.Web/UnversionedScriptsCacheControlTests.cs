using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

public sealed class UnversionedScriptsCacheControlTests(ShopGatingWebFactory factory) : IClassFixture<ShopGatingWebFactory>
{
    // /_framework/blazor.web.js is the other script covered by the middleware; the test host answers it with a redirect (it maps no framework assets),
    // so it is checked on a real stand, not here.
    [Theory]
    [InlineData("/service-worker.js?v=0a1b2c3d")]
    [InlineData("/service-worker.js")]
    public async Task ThePlainPathScripts_RevalidateOnEveryUse(string path)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(path);

        Assert.True(response.IsSuccessStatusCode, $"{path} answered {(int)response.StatusCode}: the control that the script is served at all.");
        Assert.True(response.Headers.CacheControl?.NoCache == true, $"{path} must carry Cache-Control: no-cache (got '{response.Headers.CacheControl}').");
    }

    // The control: a versioned asset is NOT touched — its URL is its version, so it keeps whatever lifetime the edge gives it.
    [Fact]
    public async Task AVersionedAsset_KeepsTheOriginsDefault()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/css/app.css?v=0a1b2c3d");

        Assert.True(response.IsSuccessStatusCode);
        Assert.Null(response.Headers.CacheControl);
    }

    // #11830 — AssetVersion hashes the stylesheets through this provider; app.css is a static asset of the Razor class library, so it must be reachable here whatever the environment.
    [Fact]
    public void TheWebRootFileProvider_ReachesTheLibrarysStylesheet()
    {
        var env = factory.Services.GetRequiredService<IWebHostEnvironment>();

        Assert.True(env.WebRootFileProvider.GetFileInfo("css/app.css").Exists);
    }

    // #11830 — the scoped CSS of every component in the library reaches the page only through the @import at the top of the host's FlowOS.Web.styles.css; a 404 on that URL drops the styles of all of them without an error.
    [Fact]
    public async Task TheScopedStylesBundle_ImportsTheLibrarysBundle_AndThatBundleIsServed()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var styles = await client.GetAsync("/FlowOS.Web.styles.css");
        Assert.True(styles.IsSuccessStatusCode, "the host's own styles bundle is served");
        var import = System.Text.RegularExpressions.Regex.Match(await styles.Content.ReadAsStringAsync(), @"@import\s+'(?<url>FlowOS\.Web\.UI[^']+\.bundle\.scp\.css)'");
        Assert.True(import.Success, "the host's styles bundle imports the library's bundle (the control: the import is there at all)");

        var bundle = await client.GetAsync("/" + import.Groups["url"].Value);

        Assert.True(bundle.IsSuccessStatusCode, $"/{import.Groups["url"].Value} answered {(int)bundle.StatusCode}");
    }
}
