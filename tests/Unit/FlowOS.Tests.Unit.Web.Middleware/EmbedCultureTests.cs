// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Embed;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// ADR-0024 §6 — a framed page's language comes from its URL, and from nowhere else in the app: the
// provider must stay silent outside /embed, or it would become the general query-string culture switch
// LocalizationExtensions deliberately keeps out (#2909).
public sealed class EmbedCultureTests
{
    private static async Task<string?> ResolveAsync(string path, string query)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        var result = await new EmbedRequestCultureProvider().DetermineProviderCultureResult(context);
        return result?.Cultures.Single().Value;
    }

    [Theory]
    [InlineData("/embed/s/sintez", "?lang=en", "en")]
    [InlineData("/embed/s/sintez", "?lang=uk&theme=dark", "uk")]
    [InlineData("/Embed/s/sintez", "?lang=en", "en")]
    public async Task UnderEmbed_ASupportedLang_IsTheCulture(string path, string query, string expected) =>
        Assert.Equal(expected, await ResolveAsync(path, query));

    [Theory]
    [InlineData("/embed/s/sintez", "")]
    [InlineData("/embed/s/sintez", "?lang=ru")]
    [InlineData("/embed/s/sintez", "?lang=EN")]
    [InlineData("/embed/s/sintez", "?culture=en")]
    [InlineData("/s/sintez", "?lang=en")]
    [InlineData("/", "?lang=en")]
    [InlineData("/embedded", "?lang=en")]
    public async Task AnywhereElse_OrWithAnUnsupportedValue_TheProviderIsSilent(string path, string query) =>
        Assert.Null(await ResolveAsync(path, query));

    [Fact]
    public void TheCircuitCulture_IsInertUntilAPageRecordsOne_ThenAppliesIt()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            var circuit = new EmbedCircuitCulture();
            circuit.Apply();
            Assert.Equal(before, CultureInfo.CurrentUICulture);

            circuit.Use(CultureInfo.GetCultureInfo("en"));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
            circuit.Apply();

            Assert.Equal("en", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("en", CultureInfo.CurrentCulture.Name);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
            CultureInfo.CurrentCulture = before;
        }
    }
}
