using System.Text.RegularExpressions;
using Bunit;
using FlowOS.Web.Components.Shared.Settings;

namespace FlowOS.Tests.Component;

// #2944 — the Простори category read as an EMPTY LIST: one row above a screenful of blank ground, and
// the owner concluded no space was configured though «Головний зал» existed. Two guards here, and the
// second is the one that matters.
public sealed class SpacesSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void Body_ExplainsThatManagementLivesOnItsOwnPage()
    {
        var cut = Render<SpacesSettingsBody>();

        var note = cut.Find("p.sp-note");
        Assert.False(string.IsNullOrWhiteSpace(note.TextContent),
            "The note is the only thing on this surface that says the blank ground below is the end of a " +
            "short entry point rather than a list that failed to load.");
    }

    // The body overrides the row law's one-line truncation for its own detail (SpacesSettingsBody.razor.css,
    // `::deep .asr-detail`), because here the detail IS the sentence explaining the category and it was cut
    // to «Додавайте, перейменовуйте, задав…» at 390px.
    //
    // A `::deep` override reaches into ANOTHER component's markup, so it is coupled to a class name no
    // compiler checks. Rename `asr-detail` in AssistRow and this override silently stops matching — the
    // truncation returns and every test still passes, which is the "scoped CSS that can never match"
    // defect class (#2459, #3002). This test fails the moment the two files stop agreeing.
    [Fact]
    public void DeepOverride_StillTargetsAClassAssistRowActuallyEmits()
    {
        var repoRoot = FindRepoRoot();
        var assistRow = File.ReadAllText(Path.Combine(
            repoRoot, "src", "Web", "FlowOS.Web", "Components", "Shared", "AssistRow.razor"));
        var bodyCss = File.ReadAllText(Path.Combine(
            repoRoot, "src", "Web", "FlowOS.Web", "Components", "Shared", "Settings", "SpacesSettingsBody.razor.css"));

        var deepTargets = Regex.Matches(bodyCss, @"::deep\s+\.([a-z0-9-]+)", RegexOptions.IgnoreCase)
            .Select(m => m.Groups[1].Value)
            .ToList();

        Assert.NotEmpty(deepTargets);
        foreach (var target in deepTargets)
            Assert.True(
                assistRow.Contains($"class=\"{target}\"", StringComparison.Ordinal),
                $"SpacesSettingsBody.razor.css overrides `::deep .{target}`, but AssistRow.razor no longer " +
                $"renders that class — the override matches nothing and the detail silently truncates again.");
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
