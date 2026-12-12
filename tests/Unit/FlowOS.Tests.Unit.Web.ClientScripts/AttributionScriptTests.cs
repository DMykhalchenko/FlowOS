// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #12748 — first and last non-direct touch: the SHIPPED attribution.js under Jint, one Engine run per page load over one stored state.
public sealed class AttributionScriptTests
{
    private const string Stub = """
        var store = {};
        var localStorage = { getItem: function (k) { return k in store ? store[k] : null; }, setItem: function (k, v) { store[k] = String(v); } };
        var cookies = '';
        var document = { referrer: '', get cookie() { return cookies; }, set cookie(v) { cookies = v.split(';')[0]; } };
        var window = { location: { search: '', host: 'flowos.in.ua', pathname: '/s/syntez' } };
        function URL(u) { this.host = u.replace(/^[a-z-]+:\/\//, '').split('/')[0]; }
        function URLSearchParams(q) {
            var pairs = q.replace(/^\?/, '').split('&').filter(Boolean).map(function (p) { return p.split('='); });
            this.getAll = function (n) { return pairs.filter(function (p) { return p[0] === n; }).map(function (p) { return decodeURIComponent(p[1] || ''); }); };
            this.get = function (n) { var all = this.getAll(n); return all.length ? all[0] : null; };
        }
        """;

    [Fact]
    public void ALaterCampaignVisit_ReplacesTheLastTouch_AndKeepsTheFirst()
    {
        var js = Start();
        Visit(js, "?utm_source=link&utm_medium=social");
        Visit(js, "?utm_source=ig&utm_medium=paid&utm_campaign=syntez-2026-12");

        Assert.Equal("social", Text(js, "window.flowosAttribution.get().utmMedium"));
        Assert.Equal("paid", Text(js, "window.flowosAttribution.getLast().utmMedium"));
        Assert.Equal("paid", Text(js, "JSON.parse(decodeURIComponent(cookies.split('=')[1])).last.utmMedium"));
        Assert.Equal("social", Text(js, "JSON.parse(decodeURIComponent(cookies.split('=')[1])).utmMedium"));
    }

    [Theory]
    [InlineData("", "/s/syntez/buy/1", "")]
    [InlineData("https://flowos.in.ua/s/syntez", "/s/syntez/buy/1", "")]
    [InlineData("https://www.liqpay.ua/checkout", "/s/syntez/buy/1", "")]
    [InlineData("https://pay.monobank.ua/x", "/s/syntez/buy/1", "")]
    [InlineData("https://pay.mbnk.biz/x", "/s/syntez/buy/1", "")]
    [InlineData("https://accounts.google.com/", "/s/syntez", "")]
    [InlineData("https://www.facebook.com/", "/account/complete-facebook-signup-form", "")]
    public void ADirectVisitOrAReturnFromPaymentOrSignIn_LeavesTheLastTouch(string referrer, string path, string search)
    {
        var js = Start();
        Visit(js, "?utm_source=ig&utm_medium=paid");
        Visit(js, search, referrer, path);

        Assert.Equal("paid", Text(js, "window.flowosAttribution.getLast().utmMedium"));
    }

    [Fact]
    public void AVisitFromAnotherSite_IsTheLastTouch()
    {
        var js = Start();
        Visit(js, "?utm_source=ig&utm_medium=paid");
        Visit(js, "", "https://www.google.com/");

        Assert.Equal("www.google.com", Text(js, "window.flowosAttribution.getLast().referrerHost"));
    }

    [Fact]
    public void ADirectFirstVisit_HasNoTouchAtAll()
    {
        var js = Start();
        Visit(js, "");

        Assert.True(js.Evaluate("window.flowosAttribution.get() === null && window.flowosAttribution.getLast() === null").AsBoolean());
    }

    [Fact]
    public void TouchesTooLongForOneCookie_KeepTheFirstTouchInIt()
    {
        var js = Start();
        var longValue = Uri.EscapeDataString(new string('ї', 150));
        Visit(js, "?utm_source=link&utm_campaign=" + longValue);
        Visit(js, "?utm_source=ig&utm_campaign=" + longValue + "&utm_content=" + longValue + "&utm_term=" + longValue);

        Assert.True(js.Evaluate("JSON.parse(decodeURIComponent(cookies.split('=')[1])).last === undefined").AsBoolean());
        Assert.Equal("link", Text(js, "JSON.parse(decodeURIComponent(cookies.split('=')[1])).utmSource"));
    }

    private static string Text(Engine js, string expression) => js.Evaluate(expression).AsString();

    private static void Visit(Engine js, string search, string referrer = "", string path = "/s/syntez")
    {
        js.SetValue("visitSearch", search).SetValue("visitReferrer", referrer).SetValue("visitPath", path);
        js.Execute("window.location.search = visitSearch; window.location.pathname = visitPath; document.referrer = visitReferrer;");
        js.Execute(File.ReadAllText(ScriptPath()));
    }

    private static Engine Start() => new Engine().Execute(Stub);

    private static string ScriptPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "src", "Web", "FlowOS.Web", "wwwroot", "js", "attribution.js");
    }
}
