// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>#13999 — in the app the router owns the history, so `studio-sheets.js` loaded with `data-routed` opens, turns and closes a sheet through it and writes no entry of its own.
/// Jint runs the SHIPPED file against a stub page of one sheet and records what it asks of the router and of the history.</summary>
public sealed class StudioSheetRoutedScriptTests
{
    private const string Opened = "{ userState: 'flowosStudioSheet' }";

    [Fact]
    public void ASheet_IsOpenedThroughTheRouter_AndTheEntryIsMarkedAsItsOwn() =>
        Assert.Equal("to /s/lotus?sheet=sched add flowosStudioSheet", Click(open: false, "{}", "", "/s/lotus?sheet=sched"));

    [Theory]
    [InlineData(Opened, "to /s/lotus?sheet=sched&day=2027-01-05 replace flowosStudioSheet")]
    [InlineData("{}", "to /s/lotus?sheet=sched&day=2027-01-05 replace -")]
    public void ADay_TakesThePlaceOfTheDayBefore(string state, string asked) => Assert.Equal(asked, Click(open: true, state, "shs-day", "/s/lotus?sheet=sched&day=2027-01-05"));

    [Theory]
    [InlineData(Opened, "back")]
    [InlineData("{}", "to /s/lotus replace -")]
    public void ClosingASheet_GoesBackToThePage_OrDrawsItInPlaceWhenTheLinkOpenedTheSheet(string state, string asked) => Assert.Equal(asked, Click(open: true, state, "shs-scrim", "/s/lotus"));

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void TheFullHeight_IsDroppedFromAClosedSheet_AndKeptOnAnOpenOne(string open, bool kept)
    {
        var js = new Engine();
        js.Execute($$"""
            var changed = null, full = true;
            function Element() {}
            function MutationObserver(told) { changed = told; this.observe = function () {}; }
            var location = { origin: 'https://0.0.0.1', pathname: '/s/lotus', href: 'https://0.0.0.1/s/lotus', search: '' };
            var history = { state: {} };
            var window = { addEventListener: function () {} };
            var sheet = { getClientRects: function () { return [{}]; }, removeAttribute: function (name) { if (name === 'data-full') full = false; } };
            var layer = {
                querySelector: function (what) { return what === '.shs' || full ? sheet : null; }, closest: function () { return null; }, contains: function () { return true; },
                getAttribute: function (name) { return name === 'data-open' ? '{{open}}' : 'sched'; }
            };
            var document = {
                currentScript: { hasAttribute: function (name) { return name === 'data-routed'; } }, documentElement: {}, addEventListener: function () {},
                querySelector: function () { return '{{open}}' === 'true' ? layer : null; },
                querySelectorAll: function () { return [layer]; }
            };
            """);
        js.Execute(Script());
        js.Execute("changed();");

        Assert.Equal(kept, js.Evaluate("full").AsBoolean());
    }

    private static string Click(bool open, string state, string kind, string href)
    {
        var js = new Engine();
        js.Execute($$"""
            function Element() {}
            function MutationObserver() { this.observe = function () {}; }
            function URL(address) {
                var parts = address.split('?');
                this.origin = 'https://0.0.0.1'; this.pathname = parts[0]; this.search = parts.length > 1 ? '?' + parts[1] : '';
                var pairs = {}; (parts[1] || '').split('&').forEach(function (p) { var at = p.split('='); pairs[at[0]] = at[1]; });
                this.searchParams = { get: function (name) { return pairs[name] || null; } };
            }
            var asked = [];
            var location = { origin: 'https://0.0.0.1', pathname: '/s/lotus', href: 'https://0.0.0.1/s/lotus', search: '' };
            var history = { state: {{state}}, back: function () { asked.push('back'); }, pushState: function () { asked.push('push'); }, replaceState: function () { asked.push('replace'); } };
            var sheet = { getClientRects: function () { return [{}]; }, querySelectorAll: function () { return []; } };
            var layer = { querySelector: function () { return sheet; }, closest: function () { return null; }, getAttribute: function () { return 'sched'; } };
            var handlers = {};
            var window = {
                addEventListener: function () { asked.push('listens to the history'); },
                Blazor: { navigateTo: function (to, how) { asked.push('to ' + to + (how.replaceHistoryEntry ? ' replace ' : ' add ') + (how.historyEntryState || '-')); } }
            };
            var document = {
                currentScript: { hasAttribute: function (name) { return name === 'data-routed'; } },
                documentElement: {},
                addEventListener: function (type, handler) { (handlers[type] = handlers[type] || []).push(handler); },
                querySelector: function (what) { return what.indexOf('data-open') > 0 && !{{(open ? "true" : "false")}} ? null : layer; },
                querySelectorAll: function () { return []; }
            };
            var anchor = new Element();
            anchor.getAttribute = function (name) { return name === 'href' ? '{{href}}' : '2027-01-05'; };
            anchor.classList = { contains: function (name) { return name === '{{kind}}'; } };
            anchor.closest = function (what) { return what === 'a[href]' ? anchor : layer; };
            """);
        js.Execute(Script());
        js.Execute("handlers.click.forEach(function (h) { h({ button: 0, target: anchor, preventDefault: function () {}, stopPropagation: function () {} }); });");
        return js.Evaluate("asked.join(', ')").AsString();
    }

    private static string Script()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web", "wwwroot", "js", "studio-sheets.js");
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);
        }

        throw new FileNotFoundException($"studio-sheets.js was not found above {AppContext.BaseDirectory}.");
    }
}
