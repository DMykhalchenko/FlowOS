using System.Text.RegularExpressions;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// F3c — the master-detail layout primitive (page-canon §2). Layout is CSS-driven; these assert the
// structural contract the CSS hooks onto.
public sealed class FlowMasterDetailTests : FlowOSTestContext
{
    [Fact]
    public void RendersBothSlots()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"m\">master</div>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"d\">detail</div>"))));

        Assert.Contains("fmd-master", cut.Markup);
        Assert.Contains("fmd-detail", cut.Markup);
        Assert.Contains("master", cut.Markup);
        Assert.Contains("detail", cut.Markup);
    }

    [Fact]
    public void DetailOpen_AddsSwapClass()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<span>d</span>")))
            .Add(p => p.DetailOpen, true));

        Assert.Contains("fmd-detail-open", cut.Markup);
    }

    [Fact]
    public void NoDetail_RendersMasterOnly()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>"))));

        Assert.Contains("fmd-master", cut.Markup);
        Assert.DoesNotContain("fmd-detail\"", cut.Markup);
    }

    // #2419 — the sheet must be pinned to the true viewport edge (not an ancestor's inset box) and
    // slide up on entrance, rather than a hard display:none→flex toggle with no motion at all.
    [Fact]
    public void SheetDetail_IsFixedAndFlushToTheViewportEdge()
    {
        var css = ReadCss();
        var rule = ExtractRuleBlock(css, ".fmd--sheet.fmd-detail-open .fmd-detail");

        Assert.Contains("position: fixed", rule);
        Assert.Contains("left: 0", rule);
        Assert.Contains("right: 0", rule);
        Assert.Contains("bottom: 0", rule);
    }

    [Fact]
    public void SheetDetail_HasAnEntranceAnimation_ThatRespectsReducedMotion()
    {
        var css = ReadCss();
        var rule = ExtractRuleBlock(css, ".fmd--sheet.fmd-detail-open .fmd-detail");

        Assert.Contains("animation:", rule);
        Assert.Contains("@keyframes fmd-sheet-in", css);
        Assert.Contains("prefers-reduced-motion", css);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(),
            "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowMasterDetail.razor.css");
        Assert.True(File.Exists(path), $"FlowMasterDetail.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found in FlowMasterDetail.razor.css");
        return match.Groups["body"].Value;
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
