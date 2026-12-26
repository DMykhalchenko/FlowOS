// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>
/// #13551 — `passkey-prompt.js`, the shipped file: the passkey offer waits for a cookie decision only where the notice can show itself.
/// </summary>
public sealed class PasskeyPromptConsentTests
{
    [Theory]
    [InlineData("null", false, true)] // the app without analytics: no markup at all
    [InlineData("'manager'", false, true)] // the app: the manager only, it never shows by itself
    [InlineData("'notice'", false, false)] // a page whose notice is up: wait for the answer
    [InlineData("'notice'", true, true)]
    public void TheOfferWaitsOnlyForANoticeThatCanShow(string markup, bool decided, bool expected)
    {
        var engine = new Engine();
        engine.Execute($$"""
            var window = { flowosConsent: { get: function () { return { decided: {{(decided ? "true" : "false")}} }; } } };
            var markup = {{markup}};
            var document = { querySelector: function (s) { return markup === 'notice' || (markup === 'manager' && s.indexOf(':not') < 0) ? {} : null; } };
            """);
        engine.Execute(File.ReadAllText(Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/wwwroot/js/passkey-prompt.js")));

        Assert.Equal(expected, engine.Evaluate("window.flowosPasskeyPrompt.isConsentDecided()").AsBoolean());
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
