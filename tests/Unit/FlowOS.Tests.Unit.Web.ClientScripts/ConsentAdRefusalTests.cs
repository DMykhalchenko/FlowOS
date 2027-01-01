// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

// #13976 — js/consent.js, the shipped file: a refusal of marketing takes back what this browser left for Meta, and nothing else does.
public sealed class ConsentAdRefusalTests
{
    private const string Key = "flowos_ad_visitor=3f2504e0-4f89-41d3-9a0c-0305e82c3301";

    private static Engine Load(string cookie, string? stored = null) => new Engine().Execute($$"""
        var posts = [], kept = {{(stored is null ? "null" : $"'{stored}'")}};
        var localStorage = { getItem: function () { return kept; }, setItem: function (k, v) { kept = v; } };
        var document = {
            cookie: '{{cookie}}', readyState: 'loading', addEventListener: function () { },
            documentElement: { style: { setProperty: function () { } } }
        };
        var window = { dispatchEvent: function () { }, requestAnimationFrame: function () { return 1; } };
        function CustomEvent() { }
        function fetch(url, init) { posts.push(init.method + ' ' + url); return { catch: function () { } }; }
        """).Execute(Source().Replace("document.cookie = COOKIE_NAME", "document.written = COOKIE_NAME", StringComparison.Ordinal));

    private static string Posts(Engine e) => e.Evaluate("posts.join()").AsString();

    [Fact]
    public void ARefusalAfterABooking_IsToldToTheServer()
    {
        var e = Load(Key);
        Assert.Equal("", Posts(e));

        e.Evaluate("window.flowosConsent.accept({ analytics: true, marketing: false })");

        Assert.Equal("POST /public/ads/refuse", Posts(e));
    }

    [Theory]
    [InlineData(Key, "true")]
    [InlineData("other=1", "false")]
    public void AYes_OrABrowserNoAdBrought_AsksNothing(string cookie, string marketing)
    {
        var e = Load(cookie);

        e.Evaluate($"window.flowosConsent.accept({{ marketing: {marketing} }})");

        Assert.Equal("", Posts(e));
    }

    [Theory]
    [InlineData("""{"marketing":false,"decided":true,"v":2}""", "POST /public/ads/refuse")]
    [InlineData("""{"marketing":true,"decided":true,"v":2}""", "")]
    public void AKeyThatOutlivedTheRefusal_IsAskedAboutAgainOnTheNextPage(string stored, string posts) => Assert.Equal(posts, Posts(Load(Key, stored)));

    private static string Source()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web", "wwwroot", "js", "consent.js");
            if (File.Exists(path))
                return File.ReadAllText(path);
        }

        throw new InvalidOperationException("consent.js was not found above the test directory");
    }
}
