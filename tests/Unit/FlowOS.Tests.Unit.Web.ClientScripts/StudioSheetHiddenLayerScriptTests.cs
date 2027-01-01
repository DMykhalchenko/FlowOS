// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>#13734 — from 48rem the phone sheets of a public space are not drawn, while a `?sheet=` link still renders one open. Jint runs the SHIPPED
/// `studio-sheets.js` against a stub page with one open layer, drawn or not: a sheet that is not drawn takes neither Tab nor a finger.</summary>
public sealed class StudioSheetHiddenLayerScriptTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Tab_IsKeptOnlyInASheetThatIsDrawn(bool drawn, bool prevented)
        => Assert.Equal(prevented, Fire(drawn, "keydown", "{ key: 'Tab', shiftKey: false }"));

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ADragOfThePage_IsCancelledOnlyUnderASheetThatIsDrawn(bool drawn, bool prevented)
        => Assert.Equal(prevented, Fire(drawn, "touchmove", "{ cancelable: true, target: {}, touches: [{ clientX: 0, clientY: 40 }] }"));

    // #13999 — a class opened over the page lies above its sheets: the sheet under it takes no gesture.
    [Theory]
    [InlineData("keydown", "{ key: 'Tab', shiftKey: false }")]
    [InlineData("touchmove", "{ cancelable: true, target: {}, touches: [{ clientX: 0, clientY: 40 }] }")]
    public void ASheetUnderAClass_TakesNothing(string type, string init) => Assert.False(Fire(drawn: true, type, init, under: true));

    private static bool Fire(bool drawn, string type, string init, bool under = false)
    {
        var js = new Engine();
        js.Execute($$"""
            function Element() {}
            var sheet = {
                getClientRects: function () { return {{(drawn ? "[{}]" : "[]")}}; },
                querySelectorAll: function () { return []; },
                contains: function () { return false; },
                focus: function () {}
            };
            var layer = { querySelector: function () { return sheet; }, closest: function () { return {{(under ? "{}" : "null")}}; } };
            var handlers = {};
            var window = { addEventListener: function () {} };
            var document = {
                addEventListener: function (type, handler) { (handlers[type] = handlers[type] || []).push(handler); },
                querySelector: function () { return layer; },
                querySelectorAll: function () { return []; }
            };
            """);
        js.Execute(Script());
        js.Execute($"var prevented = false; var event = {init}; event.preventDefault = function () {{ prevented = true; }}; handlers['{type}'].forEach(function (h) {{ h(event); }});");
        return js.Evaluate("prevented").AsBoolean();
    }

    private static string Script()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/studio-sheets.js";
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}.");
    }
}
