// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

// #13976 — js/ad-privacy.js, the shipped file: the switch per owner, the refusal in the cookie notice, the visitor key.
public sealed class AdPrivacyScriptTests
{
    private const string Stub = """
        const jar = new Map();
        const listeners = {};
        const document = {
            get cookie() { return [...jar].map(([k, v]) => `${k}=${v}`).join('; '); },
            set cookie(line) {
                const [pair, ...rest] = line.split('; ');
                const at = pair.indexOf('=');
                if (rest.includes('Max-Age=0')) { jar.delete(pair.slice(0, at)); } else { jar.set(pair.slice(0, at), pair.slice(at + 1)); }
            },
        };
        const location = { protocol: 'https:' };
        const navigator = { userAgent: 'Mozilla/5.0' };
        const crypto = { randomUUID: () => '3f2504e0-4f89-41d3-9a0c-0305e82c3301' };
        const addEventListener = (name, f) => { listeners[name] = f; };
        const removeEventListener = name => { delete listeners[name]; };
        const consent = state => jar.set('flowos-consent', encodeURIComponent(JSON.stringify(state)));
        """;

    private readonly Engine _engine = new Engine().Execute(Stub + "\n" +
        File.ReadAllText(ScriptPath()).Replace("export function", "function", StringComparison.Ordinal));

    private bool Is(string expression) => _engine.Evaluate(expression).AsBoolean();

    [Fact]
    public void ByDefault_TheVisitorCounts_UnderOneKey()
    {
        Assert.Equal("Mozilla/5.0", _engine.Evaluate("visitor('space:1').userAgent").AsString());
        Assert.True(Is("known() === visitor('space:1').key"));
    }

    [Fact]
    public void SwitchedOff_OneOwnerIsNotCounted_AndNoKeyIsMade()
    {
        Assert.True(Is("turnOff('space:1') === null"));
        Assert.True(Is("visitor('space:1') === null && known() === null && isOff('space:1')"));
        Assert.True(Is("visitor('teacher:1') !== null"));
        Assert.True(Is("turnOff('space:1') === known() && known() !== null"));
        Assert.True(Is("turnOn('space:1') === undefined && !isOff('space:1') && visitor('space:1') !== null"));
    }

    [Theory]
    [InlineData("{ decided: true, marketing: false }", true)]
    [InlineData("{ decided: true }", true)]
    [InlineData("{ decided: true, marketing: true }", false)]
    [InlineData("{ decided: false, marketing: false }", false)]
    public void OnlyAMadeChoiceAgainstMarketing_IsARefusal(string state, bool refused)
    {
        _engine.Execute($"consent({state})");

        Assert.Equal(refused, Is("refused()"));
        Assert.Equal(refused, Is("visitor('space:1') === null"));
    }

    [Fact]
    public void TheLink_FollowsTheCookieNotice_WhileItIsOnThePage()
    {
        _engine.Execute("const link = { hidden: true, isConnected: true }; follow(link);");
        Assert.False(Is("link.hidden"));

        _engine.Execute("consent({ decided: true, marketing: false }); listeners['flowos:consent-changed']();");
        Assert.True(Is("link.hidden"));

        _engine.Execute("link.isConnected = false; listeners['flowos:consent-changed']();");
        Assert.True(Is("listeners['flowos:consent-changed'] === undefined"));
    }

    private static string ScriptPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "src", "Web", "FlowOS.Web", "wwwroot", "js", "ad-privacy.js");
    }
}
