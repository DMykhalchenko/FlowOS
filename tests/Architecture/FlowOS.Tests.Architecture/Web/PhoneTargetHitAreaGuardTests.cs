using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// DEC-334 / #7616 — a phone target is at least 44 px. Three controls are drawn smaller than that and keep the look: the logo link
// (28 px), the ribbon's neighbouring cell (26 px) and the calendar's period arrows (32 px). Each reaches 44 px with an invisible
// ::after, inside a phone / coarse-pointer media query so the desktop's neighbours do not lose clicks to it. Measured live
// with elementFromPoint (not the element box, which does not see a pseudo-element): 28 → 43, 26 → 41, 32 → 43 (the probe reads
// one pixel short). This holds the rules in place; the pixels are the live measurement.
public sealed class PhoneTargetHitAreaGuardTests
{
    private static readonly (string File, string Selector)[] Rules =
    [
        ("src/Web/FlowOS.Web/wwwroot/css/app.css", ".flow-brand::after"),
        ("src/Web/FlowOS.Web/Components/Shared/FlowRing.razor.css", ".fr-peek::after"),
        ("src/Web/FlowOS.Web/Components/Shared/FlowCalendar.razor.css", ".fcal-nav-btn::after"),
    ];

    private static readonly Regex Comments = new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);

    [Fact]
    public void TheSmallPhoneTargets_KeepAnInvisibleHitAreaInsideAPhoneMediaQuery()
    {
        var missing = new List<string>();
        foreach (var (file, selector) in Rules)
        {
            var css = Comments.Replace(File.ReadAllText(Path.Combine(RepoRoot(), file)), string.Empty);
            var at = css.IndexOf(selector, StringComparison.Ordinal);
            var query = at < 0 ? -1 : css.LastIndexOf("@media (pointer: coarse), (max-width: 600px)", at, StringComparison.Ordinal);
            var closedBefore = query >= 0 && css.IndexOf("\n}\n", query, at - query, StringComparison.Ordinal) >= 0;
            if (at < 0 || query < 0 || closedBefore)
                missing.Add($"{file}: {selector} inside `@media (pointer: coarse), (max-width: 600px)`");
        }

        Assert.True(missing.Count == 0, "A phone target lost its 44px hit area (#7616):\n" + string.Join('\n', missing));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
