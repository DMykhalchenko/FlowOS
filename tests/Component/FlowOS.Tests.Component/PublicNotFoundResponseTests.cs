// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Localization;
using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #14084 — the public not-found document is written from outside the app's own head, so it has to take the theme itself: the cookie for the first paint, theme.js for a person whose phone is dark and has no cookie yet.
public sealed class PublicNotFoundResponseTests
{
    [Theory]
    [InlineData("flowos-theme=dark", "dark")]
    [InlineData("flowos-theme=light", "light")]
    [InlineData("", "light")]
    public async Task TheDocument_TakesTheThemeOfTheCookie_AndRunsTheThemeScript(string cookie, string theme)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = cookie;
        context.Response.Body = new MemoryStream();

        await PublicNotFoundResponse.WriteAsync(context, new StringLocalizer<PublicResource>(
            new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance)));

        context.Response.Body.Position = 0;
        var html = await new StreamReader(context.Response.Body).ReadToEndAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Contains($"data-theme=\"{theme}\"", html, StringComparison.Ordinal);
        Assert.Contains($"<script src=\"/js/theme.js?v={AssetVersion.OfScript("theme")}\"></script>", html, StringComparison.Ordinal);
    }
}
