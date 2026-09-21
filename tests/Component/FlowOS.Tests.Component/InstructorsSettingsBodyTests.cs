using System.Text.RegularExpressions;
using Bunit;
using FlowOS.Web.Components.Shared.Settings;

namespace FlowOS.Tests.Component;

// #4764 — instructors were reachable only through the venue flow, so creating a teacher read as part of
// setting up a room. The Settings category is the one documented way in, sibling to «Простори».
public sealed class InstructorsSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void Body_LinksToTheInstructorRoster_NotToVenues()
    {
        var cut = Render<InstructorsSettingsBody>();

        var hrefs = cut.FindAll("a").Select(a => a.GetAttribute("href")).ToList();

        Assert.Contains("/practitioner/instructors", hrefs);
        Assert.DoesNotContain("/practitioner/venues", hrefs);
    }

    [Fact]
    public void Body_ExplainsThatManagementLivesOnItsOwnPage()
    {
        var cut = Render<InstructorsSettingsBody>();

        Assert.False(string.IsNullOrWhiteSpace(cut.Find("p.in-note").TextContent));
    }

    // Same coupling as SpacesSettingsBodyTests: a `::deep` override targets a class AssistRow emits, and
    // nothing at compile time notices when the two files stop agreeing.
    [Fact]
    public void DeepOverride_StillTargetsAClassAssistRowActuallyEmits()
    {
        var shared = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared");
        var assistRow = File.ReadAllText(Path.Combine(shared, "AssistRow.razor"));
        var bodyCss = File.ReadAllText(Path.Combine(shared, "Settings", "InstructorsSettingsBody.razor.css"));

        var deepTargets = Regex.Matches(bodyCss, @"::deep\s+\.([a-z0-9-]+)", RegexOptions.IgnoreCase)
            .Select(m => m.Groups[1].Value)
            .ToList();

        Assert.NotEmpty(deepTargets);
        foreach (var target in deepTargets)
            Assert.True(
                assistRow.Contains($"class=\"{target}\"", StringComparison.Ordinal),
                $"InstructorsSettingsBody.razor.css overrides `::deep .{target}`, but AssistRow.razor no longer renders that class.");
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
