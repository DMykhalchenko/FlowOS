// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9202 — the filter chevron is a MarkupString, which Blazor never stamps with the component's scope attribute, so a scoped rule
// on it compiles to `svg[b-…]` and matches nothing. Its size and stroke must come through ::deep, and the glyph must carry its own size.
public sealed class StudioClassesFilterChevronCssGuardTests
{
    [Fact]
    public void FilterChevronRules_ReachTheUnscopedSvg_ThroughDeep()
    {
        var css = Read("Components", "Pages", "Public", "StudioClassesPage.razor.css");
        Assert.Matches(new Regex(@"\.cls-filter-trigger\s+::deep\s+svg\s*\{[^}]*width:\s*14px"), css);
        Assert.Matches(new Regex(@"\.cls-filter-trigger\.cls-filter-open\s+::deep\s+svg\s*\{[^}]*rotate\(180deg\)"), css);
        Assert.DoesNotMatch(new Regex(@"\.cls-filter-trigger(\.cls-filter-open)?\s+svg\s*\{"), css);
    }

    [Fact]
    public void FilterChevronGlyph_CarriesItsOwnSize()
    {
        var razor = Read("Components", "Pages", "Public", "StudioClassesPage.razor");
        Assert.Contains("<svg width=\\\"14\\\" height=\\\"14\\\"", razor);
    }

    private static string Read(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return File.ReadAllText(Path.Combine([dir!.FullName, "src", "Web", "FlowOS.Web", .. parts]));
    }
}
