using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7123 — the wide settings master list is in-flow overflow of the viewport-clamped settings surface, so
// .flow-content's own end padding is not part of its scroll extent. With a short detail beside it the last
// categories rested under the dock fade and could not be scrolled clear. The list reserves the dock + fade
// ramp itself, like .ss-body does (#3315).
public sealed class SettingsMasterListDockReserveCssGuardTests
{
    [Fact]
    public void SsList_ReservesTheDockFadeAsBottomPadding()
    {
        var css = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web",
            "Components", "Shared", "SettingsShell.razor.css"));
        var rule = Regex.Match(css, @"\.ss-list\s*\{(?<body>[^}]*)\}");
        Assert.True(rule.Success, "CSS rule '.ss-list' not found");

        var padding = Regex.Match(rule.Groups["body"].Value, @"(?<![-\w])padding\s*:\s*(?<value>[^;]+);");
        Assert.True(padding.Success, "padding declaration not found in .ss-list");
        Assert.Contains("--dock-fade-h", padding.Groups["value"].Value);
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
