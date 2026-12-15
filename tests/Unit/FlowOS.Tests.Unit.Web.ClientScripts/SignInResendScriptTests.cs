// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #12909 — the code step's resend countdown, executed as the SHIPPED JavaScript against a minimal DOM stub.
/// The case that matters is the replaced form: an interactive page throws the prerendered nodes away.
public sealed class SignInResendScriptTests
{
    private const string Stub = """
        var current = null, ticks = null;
        function makeForm(seconds) {
            var key = { disabled: true }, wait = { textContent: 'через 0:0' + seconds };
            return {
                key: key, wait: wait,
                getAttribute: function () { return String(seconds); },
                querySelector: function (s) { return s === 'button' ? key : wait; }
            };
        }
        var document = { getElementById: function () { return current; } };
        var window = { setInterval: function (fn) { ticks = fn; return 1; } };
        function seconds(n) { for (var i = 0; i < n; i++) ticks(); }
        """;

    [Fact]
    public void TheKeyOpensWhenTheWaitRunsOut()
    {
        var js = Load();
        js.Execute("current = makeForm(3); seconds(3);");
        Assert.True(js.Evaluate("current.key.disabled").AsBoolean());
        Assert.Equal("через 0:01", js.Evaluate("current.wait.textContent").AsString());

        js.Execute("seconds(1);");

        Assert.False(js.Evaluate("current.key.disabled").AsBoolean());
        Assert.Equal("", js.Evaluate("current.wait.textContent").AsString());
    }

    [Fact]
    public void AFormTheCircuitPutInPlaceOfThePrerenderedOne_CountsDownAndOpens()
    {
        var js = Load();
        js.Execute("current = makeForm(3); seconds(2); current = makeForm(3); seconds(4);");

        Assert.False(js.Evaluate("current.key.disabled").AsBoolean());
    }

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Stub);
        engine.Execute(File.ReadAllText(Find("src/Web/FlowOS.Web/wwwroot/js/sign-in-resend.js")));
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
