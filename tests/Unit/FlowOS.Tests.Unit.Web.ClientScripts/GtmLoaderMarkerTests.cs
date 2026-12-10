using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #11958 — the declarative [data-track-event] markers of gtm-loader.js, executed as the SHIPPED JavaScript against a
/// minimal DOM stub. The conversion form's success state is prerendered and then drawn again by the interactive circuit
/// as a new node: one state, one event. A reload or a back/forward return draws a state already counted.
///
/// What this covers: how many pushes reach the dataLayer. What it cannot: GTM and GA4 themselves — that is the live check.
public sealed class GtmLoaderMarkerTests
{
    private const string Stub = """
        var window = this;
        var navType = 'navigate';
        var performance = { getEntriesByType: function (t) { return t === 'navigation' ? [{ type: navType }] : []; } };
        window.location = { pathname: '/bring-flowos', search: '?done=1', href: 'https://flowos.test/bring-flowos?done=1' };
        window.addEventListener = function () { };
        class El {
            constructor(attrs) { this.attributes = []; this.nodeType = 1; for (var k in attrs) this.setAttribute(k, attrs[k]); }
            hasAttribute(n) { return this.attributes.some(function (a) { return a.name === n; }); }
            getAttribute(n) { var a = this.attributes.find(function (x) { return x.name === n; }); return a ? a.value : null; }
            setAttribute(n, v) { if (!this.hasAttribute(n)) this.attributes.push({ name: n, value: v }); }
            matches(s) {
                if (s === '[data-track-view]:not([data-track-watched])') return this.hasAttribute('data-track-view') && !this.hasAttribute('data-track-watched');
                return s === '[data-track-event]' && this.hasAttribute('data-track-event');
            }
            querySelectorAll() { return []; }
        }
        var page = [];
        var observer = null;
        class MutationObserver { constructor(fn) { observer = fn; } observe() { } }
        var document = {
            readyState: 'complete',
            body: {},
            head: { appendChild: function () { } },
            querySelector: function () { return null; },
            addEventListener: function () { },
            querySelectorAll: function (sel) {
                if (sel.indexOf('[data-track-view]') === 0) return page.filter(function (e) { return e.hasAttribute('data-track-view') && !e.hasAttribute('data-track-watched'); });
                return page.filter(function (e) { return e.hasAttribute('data-track-event') && !e.hasAttribute('data-tracked'); });
            }
        };
        function marker(source) { return new El({ 'data-track-event': 'generate_lead', 'data-track-source': source || 'conversion_form' }); }
        function circuitRedraws(el) { observer([{ type: 'childList', addedNodes: [el] }]); }
        function views() { return window.dataLayer.filter(function (e) { return e && e.event === 'role_section_view'; }).length; }
        function leads() { return window.dataLayer.filter(function (e) { return e && e.event === 'generate_lead'; }).length; }
        """;

    [Fact]
    public void ThePrerenderedSuccessState_RedrawnByTheCircuit_CountsOnce()
    {
        var js = Load("navigate", "page.push(marker());");
        js.Execute("circuitRedraws(marker());");

        Assert.Equal(1, js.Evaluate("leads()").AsNumber());
    }

    [Theory]
    [InlineData("reload")]
    [InlineData("back_forward")]
    public void AReturnToTheSuccessPage_CountsNothing_EvenAfterTheCircuitRedraws(string navType)
    {
        var js = Load(navType, "page.push(marker());");
        js.Execute("circuitRedraws(marker());");

        Assert.Equal(0, js.Evaluate("leads()").AsNumber());
    }

    // The control for the two above: a state that is NOT the one already drawn still fires, so the dedupe is by
    // state and not a blanket refusal of a second event.
    [Fact]
    public void ADifferentState_AppearingLater_StillCounts()
    {
        var js = Load("navigate", "page.push(marker());");
        js.Execute("circuitRedraws(marker('another_surface'));");

        Assert.Equal(2, js.Evaluate("leads()").AsNumber());
    }

    // #7608 — the success address also carries ?fos_evt=bring_flowos_submit, which the loader strips. Measured on staging
    // 2026-12-10: the prerendered marker was keyed under the address WITH fos_evt, the circuit's redraw under the stripped
    // one, so one success state pushed generate_lead twice. The address is stripped before the first scan.
    [Fact]
    public void TheSuccessState_ReachedByAnAddressWithAnEvent_CountsTheLeadOnce_AndTheEventOnce()
    {
        var js = Load("navigate", """
            window.location = { pathname: '/bring-flowos', search: '?done=1&fos_evt=bring_flowos_submit&fos_ep_role=owner',
                href: 'https://flowos.test/bring-flowos?done=1&fos_evt=bring_flowos_submit&fos_ep_role=owner' };
            class URL {
                constructor(href) {
                    var q = href.indexOf('?'), self = this;
                    this.base = q < 0 ? href : href.slice(0, q);
                    this.pathname = this.base.replace(/^https?:\/\/[^/]+/, '');
                    this.pairs = q < 0 ? [] : href.slice(q + 1).split('&').filter(Boolean).map(function (p) { var i = p.indexOf('='); return [p.slice(0, i), p.slice(i + 1)]; });
                    this.searchParams = {
                        get: function (k) { var p = self.pairs.find(function (x) { return x[0] === k; }); return p ? p[1] : null; },
                        keys: function () { return self.pairs.map(function (x) { return x[0]; }); },
                        delete: function (k) { self.pairs = self.pairs.filter(function (x) { return x[0] !== k; }); }
                    };
                }
                get search() { return this.pairs.length ? '?' + this.pairs.map(function (x) { return x[0] + '=' + x[1]; }).join('&') : ''; }
                toString() { return this.base + this.search; }
            }
            window.history = { state: null, replaceState: function (s, t, url) { var u = new URL(url); window.location = { pathname: u.pathname, search: u.search, href: url }; } };
            page.push(marker());
            """);
        js.Execute("circuitRedraws(marker());");

        Assert.Equal(1, js.Evaluate("leads()").AsNumber());
        Assert.Equal(1, js.Evaluate("window.dataLayer.filter(function (e) { return e && e.event === 'bring_flowos_submit'; }).length").AsNumber());
        Assert.Equal("?done=1", js.Evaluate("window.location.search").AsString());
    }

    // #7608 — [data-track-view] fires when the section reaches the screen, not when it is rendered, and once per state.
    private const string Viewport = """
        var io = null;
        class IntersectionObserver { constructor(fn) { io = { fn: fn, watched: [] }; } observe(el) { io.watched.push(el); } unobserve() { } }
        function section(role) { return new El({ 'data-track-view': 'role_section_view', 'data-track-view-role': role }); }
        function reaches(el, yes) { io.fn([{ target: el, isIntersecting: yes }]); }
        """;

    [Fact]
    public void ARenderedSection_IsNotAView_UntilItReachesTheScreen_AndThenCountsOnce()
    {
        var js = Load("navigate", Viewport + "var teacher = section('teacher'); page.push(teacher);");

        Assert.Equal(0, js.Evaluate("views()").AsNumber());
        Assert.Equal(1, js.Evaluate("io.watched.length").AsNumber());
        js.Execute("reaches(teacher, false);");
        Assert.Equal(0, js.Evaluate("views()").AsNumber());

        js.Execute("reaches(teacher, true); reaches(teacher, true);");
        Assert.Equal(1, js.Evaluate("views()").AsNumber());
        Assert.Equal("teacher", js.Evaluate("window.dataLayer.find(function (e) { return e && e.event === 'role_section_view'; }).role").AsString());
    }

    // The control: another role is another state, and the circuit's redraw of one already seen is not a second view.
    [Fact]
    public void AnotherSection_IsAnotherView_ButTheRedrawOfOneSeenIsNot()
    {
        var js = Load("navigate", Viewport + "var teacher = section('teacher'); page.push(teacher);");
        js.Execute("reaches(teacher, true);");
        js.Execute("var redrawn = section('teacher'); circuitRedraws(redrawn); reaches(redrawn, true);");
        js.Execute("var space = section('space'); circuitRedraws(space); reaches(space, true);");

        Assert.Equal(2, js.Evaluate("views()").AsNumber());
    }

    private static Engine Load(string navType, string seed)
    {
        var engine = new Engine();
        engine.Execute(Stub);
        engine.Execute($"navType = '{navType}';");
        engine.Execute(seed);
        engine.Execute(File.ReadAllText(Find("src/Web/FlowOS.Web/wwwroot/js/gtm-loader.js")));
        return engine;
    }

    private static string Find(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} not found above {AppContext.BaseDirectory}");
    }
}
