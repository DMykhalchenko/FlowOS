using System.Text.RegularExpressions;
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #2459 — FlowPlate.razor.css must never contain a "> * + *::before"-style rule targeting
// @ChildContent's own elements: Blazor's CSS isolation stamps the scope attribute from FlowPlate's
// own scope, but @ChildContent elements carry the CONSUMER's scope attribute instead, so a selector
// like `.fp > * + *::before` can never match anything — dead CSS that reads as a working separator.
public sealed class FlowPlateTests : FlowOSTestContext
{
    [Fact]
    public void RendersChildContent()
    {
        var cut = Render<FlowPlate>(p => p
            .Add(c => c.ChildContent, (RenderFragment)(b => b.AddMarkupContent(0, "<button>Key</button>"))));

        Assert.Contains("Key", cut.Markup);
        Assert.Single(cut.FindAll(".fp"));
    }

    [Fact]
    public void Css_HasNoDeadChildContentSeparatorRule()
    {
        var css = ReadCss();

        // A direct-child combinator immediately after .fp/.fp-stack, targeting a ::before, can never
        // match consumer-rendered @ChildContent under Blazor's CSS-isolation scoping model. Requires
        // an actual rule (selector followed by `{`), not just prose mentioning the dead pattern.
        Assert.DoesNotMatch(new Regex(@"\.fp(-stack)?\s*>\s*\*\s*\+\s*\*::before\s*\{"), css);
    }

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(),
            "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowPlate.razor.css");
        Assert.True(File.Exists(path), $"FlowPlate.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
