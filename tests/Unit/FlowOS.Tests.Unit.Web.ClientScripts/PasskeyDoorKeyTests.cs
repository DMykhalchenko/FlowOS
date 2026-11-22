using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #11167 — the door's «Вхід» key, executed as the SHIPPED passkey.js against a stub of the WebAuthn API that behaves like
/// Chrome on Android: aborting the page's conditional request is ASYNCHRONOUS (the browser lets go of it later), and a modal
/// `credentials.get` started before that is refused. Desktop Chrome and Safari tolerate it, so the key looked dead only on a phone.
///
/// What this covers: the ORDER of the two ceremonies and that a refusal is not swallowed. What it cannot: that Chrome Android
/// really releases the request when the aborted promise settles — that is the live check, on a phone.
public sealed class PasskeyDoorKeyTests
{
    private const string Stub = """
        var listeners = {}, calls = [], log = [], releaseConditional = null, conditionalLive = false, navigatedTo = null;
        class Element { constructor(name) { this.name = name; this.attrs = {}; }
            getAttribute(n) { return this.attrs[n] === undefined ? null : this.attrs[n]; }
            setAttribute(n, v) { this.attrs[n] = v; } removeAttribute(n) { delete this.attrs[n]; }
            closest(sel) { return sel === '[data-passkey-key]' ? this : null; } focus() { log.push('focus-field'); } }
        var key = new Element('key'); key.attrs['data-passkey-key'] = 'true'; key.attrs['data-return-url'] = '/';
        var field = new Element('PhoneNumber');
        var form = { querySelector: function (s) { return s.indexOf('PhoneNumber') >= 0 ? field : { value: '/' }; } };
        var doorInput = new Element('webauthn');
        var window = {
            location: { search: '', assign: function (u) { navigatedTo = u; } },
            localStorage: { getItem: function () { return null; }, setItem: function () { } },
            PublicKeyCredential: { isConditionalMediationAvailable: function () { return Promise.resolve(true); } },
            navigator: { credentials: { get: function (o) {
                calls.push(o.mediation || 'modal');
                if (o.mediation === 'conditional') {
                    conditionalLive = true;
                    return new Promise(function (resolve, reject) {
                        o.signal.addEventListener('abort', function () {
                            // the browser lets go LATER, not when abort() returns
                            releaseConditional = function () { conditionalLive = false; reject(new Error('AbortError')); };
                        });
                    });
                }
                if (conditionalLive) { log.push('modal-refused'); return Promise.reject(new Error('NotAllowedError: a request is already pending')); }
                log.push('modal-started');
                return Promise.resolve(null);
            } } },
            fetch: function () { return Promise.resolve({ ok: true, json: function () { return Promise.resolve({ challenge: 'AAAA', allowCredentials: [] }); } }); },
            setTimeout: function (fn, ms) { return 0; },
            atob: function (s) { return ''; }, btoa: function (s) { return ''; }, MutationObserver: undefined
        };
        var navigator = window.navigator;
        function AbortController_() { var l = []; this.signal = { addEventListener: function (t, fn) { l.push(fn); } }; this.abort = function () { l.forEach(function (f) { f(); }); }; }
        var AbortController = AbortController_;
        var document = {
            readyState: 'complete',
            querySelector: function (s) { return s === 'form#af' ? form : (s.indexOf('webauthn') >= 0 ? doorInput : null); },
            querySelectorAll: function () { return []; },
            addEventListener: function (t, fn) { (listeners[t] = listeners[t] || []).push(fn); }
        };
        var Element_ = Element;
        function click() { listeners.click.forEach(function (fn) { fn({ target: key, preventDefault: function () { } }); }); }
        """;

    [Fact]
    public void TheModalCeremony_WaitsUntilTheConditionalOneHasLetGo()
    {
        var js = Load();
        js.Advanced.ProcessTasks();

        js.Execute("click();");
        js.Advanced.ProcessTasks();

        Assert.Equal("conditional", js.Evaluate("calls.join(',')").AsString());

        js.Execute("releaseConditional();");
        js.Advanced.ProcessTasks();

        Assert.Equal("conditional,modal", js.Evaluate("calls.join(',')").AsString());
        Assert.DoesNotContain("modal-refused", js.Evaluate("log.join(',')").AsString(), StringComparison.Ordinal);
        Assert.StartsWith("modal-started", js.Evaluate("log.join(',')").AsString(), StringComparison.Ordinal);
    }

    [Fact]
    public void WhenTheConditionalCeremonyNeverLetsGo_TheKeyStillStartsTheModalOneAfterTheBoundedWait()
    {
        var js = Load();
        js.Advanced.ProcessTasks();
        js.Execute("click();");
        js.Advanced.ProcessTasks();

        js.Execute("fireTimeouts();");
        js.Advanced.ProcessTasks();

        Assert.Equal("conditional,modal", js.Evaluate("calls.join(',')").AsString());
    }

    private static Engine Load()
    {
        var engine = new Engine(o => o.Strict(false));
        engine.Execute(Stub.Replace("setTimeout: function (fn, ms) { return 0; },",
            "setTimeout: function (fn, ms) { timeouts.push(fn); return timeouts.length; },"));
        engine.Execute("var timeouts = []; function fireTimeouts() { var t = timeouts; timeouts = []; t.forEach(function (f) { f(); }); }");
        // passkey.js is an IIFE over `window`; give it the stub's globals.
        engine.Execute("var self = window; for (var k in window) { if (!(k in this)) this[k] = window[k]; }");
        engine.Execute(File.ReadAllText(Find("src/Web/FlowOS.Web/wwwroot/js/passkey.js")));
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
