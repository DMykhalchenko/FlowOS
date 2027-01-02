// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #14129 — what the app stops while «Немає інтернету» stands on the screen, executed as the SHIPPED JavaScript against a minimal DOM stub.
public sealed class ShellOfflineGuardTests
{
    private const string Stub = """
        var band = false, listeners = {}, captured = true;
        function Element(kind) { this.kind = kind; }
        Element.prototype.matches = function (s) { return this.kind === 'textarea' ? s.indexOf('textarea') === 0 : this.kind === 'input' ? s.indexOf('input') === 0 : false; };
        var document = { querySelector: function (s) { return band && s === '.cb-band' ? {} : null; } };
        var window = { addEventListener: function (t, fn, capture) { listeners[t] = fn; captured = captured && capture; } };
        function fire(type, kind, key) {
            var e = { target: new Element(kind), key: key, prevented: false, stopped: false, preventDefault: function () { this.prevented = true; }, stopImmediatePropagation: function () { this.stopped = true; } };
            listeners[type](e);
            return (e.prevented ? 'p' : '') + (e.stopped ? 's' : '');
        }
        """;

    [Theory]
    [InlineData("mousedown", "button", "", "ps")]
    [InlineData("click", "button", "", "ps")]
    [InlineData("submit", "form", "", "ps")]
    [InlineData("keydown", "button", "Enter", "ps")]
    [InlineData("keydown", "button", " ", "ps")]
    [InlineData("keydown", "input", "Enter", "ps")]
    [InlineData("keydown", "input", " ", "")]
    [InlineData("keydown", "textarea", " ", "")]
    [InlineData("keydown", "textarea", "Enter", "s")]
    [InlineData("keydown", "button", "Tab", "")]
    public void WhileTheBandStands_NothingIsPressed_AndATextGoesOn(string type, string on, string key, string stopped)
    {
        var js = Load();

        Assert.Equal(string.Empty, js.Evaluate($"fire('{type}', '{on}', '{key}')").AsString());
        js.Execute("band = true;");
        Assert.Equal(stopped, js.Evaluate($"fire('{type}', '{on}', '{key}')").AsString());
        Assert.True(js.Evaluate("captured").AsBoolean());
    }

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Stub);
        engine.Execute(File.ReadAllText(Path.Combine(Root(), "src", "App", "FlowOS.App", "wwwroot", "js", "offline-guard.js")));
        return engine;
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
