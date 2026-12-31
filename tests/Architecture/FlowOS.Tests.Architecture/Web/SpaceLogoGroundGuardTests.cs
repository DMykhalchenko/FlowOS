// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D52-P12 (#13803) — in the dark theme the logo of a space lies on the light <c>--avatar-space</c>, because a dark transparent logo is lost on a dark mark. The ground hangs on one class, so a new
/// place that draws a logo without it brings the defect back without an error anywhere.
/// </summary>
public sealed class SpaceLogoGroundGuardTests
{
    private static readonly string Host = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    // Their mark is light in both themes already: the pale sign of a cover (`--cover-sign`, #9100) and the printed poster.
    private static readonly HashSet<string> LightInBothThemes = ["CatalogCard.razor", "PractitionerPublicProfilePage.razor", "PractitionerDetail.razor", "PosterSheet.razor"];

    // Components that draw a logo given to them under a neutral name.
    private static readonly string[] Shared =
        ["PhotoOrInitials.razor", "PublicDeskFrame.razor", "AssistRow.razor", "MyTeachersView.razor", "InboxMessagesTab.razor", "InboxConversation.razor", "FavoriteRow.razor", "TrustReflectionSheet.razor"];

    private static readonly Regex Img = new(@"<img\b(?:""[^""]*""|[^>""])*>", RegexOptions.Singleline);

    private static bool DrawsALogo(string file, string tag) =>
        tag.Contains("data-initials", StringComparison.Ordinal)
        && (Regex.IsMatch(tag, "logo", RegexOptions.IgnoreCase) || Shared.Contains(Path.GetFileName(file)));

    [Fact]
    public void EveryImageOfASpaceLogo_CarriesTheClassOfTheLightGround()
    {
        var logos = WebSources.Enumerate(Path.Combine(Host, "Components"), "*.razor", SearchOption.AllDirectories)
            .Where(file => !LightInBothThemes.Contains(Path.GetFileName(file)))
            .SelectMany(file => Img.Matches(File.ReadAllText(file)).Select(m => (File: Path.GetFileName(file), Tag: m.Value)))
            .Where(x => DrawsALogo(x.File, x.Tag))
            .ToList();

        Assert.True(logos.Count >= 20, $"only {logos.Count} logo images were found: the scan no longer sees them");
        Assert.All(Shared, file => Assert.Contains(logos, x => x.File == file));

        var bare = logos.Where(x => !x.Tag.Contains("space-logo", StringComparison.Ordinal) || Regex.IsMatch(x.Tag, @"class=""dp-space-logo""")).Select(x => $"{x.File}: {x.Tag}").ToList();
        Assert.True(bare.Count == 0, "a space logo without the class «space-logo»:\n" + string.Join("\n", bare));
    }

    [Fact]
    public void TheClass_PaintsTheLightGround_InTheDarkThemeOnly_AndNotUnderTheDrawnInitials()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(Host, "wwwroot", "css", "app.css")));
        var rules = Regex.Matches(css, @"^([^\n{}]*\.space-logo[^\n{}]*)\{([^}]*)\}", RegexOptions.Multiline);

        // The other rule only repeats the mark's own ground over the initials that stand under a logo in the message lists.
        var rule = Assert.Single(rules, r => r.Groups[2].Value.Contains("--avatar-space", StringComparison.Ordinal));
        Assert.StartsWith("[data-theme=\"dark\"] ", rule.Groups[1].Value, StringComparison.Ordinal);
        Assert.Contains(":not([src^=\"data:image/svg+xml,\"])", rule.Groups[1].Value, StringComparison.Ordinal);
        Assert.Contains("background: var(--avatar-space);", rule.Groups[2].Value, StringComparison.Ordinal);

        // The exclusion is the address photo-fallback.js writes.
        Assert.Contains("'data:image/svg+xml,'", File.ReadAllText(WebSources.Resolve(Path.Combine(Host, "wwwroot", "js", "photo-fallback.js"))), StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Path.GetDirectoryName(dir);

        return dir ?? throw new InvalidOperationException("FlowOS.sln not found");
    }
}
