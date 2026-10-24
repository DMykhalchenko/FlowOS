using Bunit;
using FlowOS.Web.Components.Pages.Errors;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Component;

// D32-E4 (DEC-292, #7529) — the 500 shows a code to read out and sends it with the support message; with no code
// (the page opened by hand) it shows none rather than inventing one.
public sealed class ServerErrorPageTests : FlowOSTestContext
{
    private IRenderedComponent<ServerErrorPage> RenderWith(string? ref_ = null, string? from = null)
    {
        var http = new DefaultHttpContext();
        var cookies = new List<string>();
        if (ref_ is not null) cookies.Add($"flowos-error-ref={ref_}");
        if (from is not null) cookies.Add($"flowos-error-from={Uri.EscapeDataString(from)}");
        if (cookies.Count > 0) http.Request.Headers.Cookie = string.Join("; ", cookies);

        return Render<ServerErrorPage>(p => p.AddCascadingValue<HttpContext?>(http));
    }

    [Fact]
    public void WithACode_ShowsItCopyableAndPutsItInTheSupportLink()
    {
        var cut = RenderWith("7f3a21c0aabbccddeeff001122334455", "/me/feed");

        Assert.Equal("7F3A-21C0", cut.Find(".se-code-value").TextContent);
        Assert.Equal("7F3A-21C0", cut.Find("[data-copy]").GetAttribute("data-copy"));
        Assert.Contains("7F3A-21C0", Uri.UnescapeDataString(cut.Find("a.se-secondary").GetAttribute("href")!));
        Assert.Equal("/me/feed", cut.Find("a.se-primary").GetAttribute("href"));
    }

    [Fact]
    public void WithoutACode_ShowsNoCode_AndRetriesTheHomePage()
    {
        var cut = RenderWith();

        Assert.Empty(cut.FindAll(".se-code"));
        Assert.Equal("/", cut.Find("a.se-primary").GetAttribute("href"));
        Assert.Equal("/feedback", cut.Find("a.se-secondary").GetAttribute("href"));
    }

    [Fact]
    public void ACookieOfTheWrongShape_ShowsNoCode_AndNoForeignRetry()
    {
        var cut = RenderWith("<script>alert(1)</script>", "//evil.example/x");

        Assert.Empty(cut.FindAll(".se-code"));
        Assert.Equal("/", cut.Find("a.se-primary").GetAttribute("href"));
    }
}
