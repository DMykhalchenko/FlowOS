using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #9559 — on a tablet in portrait the «Меню» sheet was a 44 px strip. `.ls-sheet` becomes a centred
// `width: fit-content` window from 768 px; the menu's content is flex with no intrinsic width, so the
// window collapsed to nothing. The boards draw the panel from 1024 px and a bottom sheet below it (spec:
// «Below 1024 px the same markup is a bottom sheet»), so between 768 and 1023 px the menu has to take
// the phone's geometry back: flush to the edges, width from the viewport. A layout cannot be measured in
// a unit test, so this holds the rule that makes it: the override exists, covers exactly the band the
// generic window rule leaves, and sets the properties that the window rule set.
public sealed class LauncherSheetTabletBandGuardTests
{
    private static readonly string Css = File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "LauncherSheet.razor.css"));

    // The control: the generic window rule is what the override answers. If it ever goes, so can the override — but the guard
    // must not pass by matching an empty block.
    [Fact]
    public void TheGenericSheet_BecomesAFitContentWindowFrom768()
    {
        var generic = Regex.Match(Css, @"@media\s*\(min-width:\s*768px\)\s*\{(?<body>.*?)\n\}", RegexOptions.Singleline);

        Assert.True(generic.Success, "the generic @media (min-width: 768px) block of LauncherSheet.razor.css was not found.");
        Assert.Contains("width: fit-content", generic.Groups["body"].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMenuSheet_KeepsTheBottomSheetGeometry_BetweenTheWindowLineAndThePanel()
    {
        var band = Regex.Match(Css, @"@media\s*\(min-width:\s*768px\)\s*and\s*\(max-width:\s*1023\.98px\)\s*\{(?<body>.*?)\n\}", RegexOptions.Singleline);

        Assert.True(band.Success, "no @media (min-width: 768px) and (max-width: 1023.98px) block: the menu sheet collapses to a strip on a tablet in portrait (#9559).");

        var rule = Regex.Match(band.Groups["body"].Value, @"\.ls-sheet--menu\s*\{(?<body>[^}]*)\}").Groups["body"].Value;
        Assert.False(string.IsNullOrWhiteSpace(rule), "the band has no .ls-sheet--menu rule.");
        foreach (var declaration in new[] { "left: 0", "right: 0", "bottom: 0", "margin-inline: 0", "width: auto", "max-width: none" })
            Assert.True(rule.Contains(declaration, StringComparison.Ordinal), $"the tablet band must set `{declaration}` on .ls-sheet--menu — the generic window rule set its counterpart.");
    }

    // #9566 (owner 2026-11-05, boards TabletMenuMe / TabletMenuMeNoName): the PERSON alone is a panel from 768 px, not the bottom sheet — 384 wide, 12 px from the right, 68 px from the top.
    [Fact]
    public void ThePersonAlone_IsA384PanelUnderTheAvatar_InTheTabletBand()
    {
        var band = Regex.Match(Css, @"@media\s*\(min-width:\s*768px\)\s*and\s*\(max-width:\s*1023\.98px\)\s*\{(?<body>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(band.Success, "the tablet band is missing.");

        var rule = Regex.Match(band.Groups["body"].Value, @"\.ls-sheet--me\s*\{(?<body>[^}]*)\}").Groups["body"].Value;
        Assert.False(string.IsNullOrWhiteSpace(rule), "the tablet band has no .ls-sheet--me rule: the person's sheet would be a full-width bottom sheet again (#9566).");
        foreach (var declaration in new[] { "width: 384px", "right: 12px", "top: 68px", "left: auto", "bottom: auto", "border-radius: 28px" })
            Assert.True(rule.Contains(declaration, StringComparison.Ordinal), $"the panel must set `{declaration}` — board TabletMenuMe.");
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
