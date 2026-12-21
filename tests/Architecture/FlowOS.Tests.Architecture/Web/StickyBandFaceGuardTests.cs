using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D52-K6f (owner 09.11): a sticky band — the head of a sheet, the head of a feed, a search, a pinned foot — continues the surface beneath it. A band pinned to the TOP is painted with the
/// face of that surface (the page's gradient at the same screen point, <c>--key-face-fill</c> or <c>--bg-grad</c> fixed, or the host's own <c>--sticky-face</c>), never a flat colour token over a gradient, which is
/// what showed a light rectangle with gaps (#9906). A band pinned to the BOTTOM may take the end of the gradient it sits on (<c>--sheet-bottom</c>, <c>--bg-bottom</c>), never <c>--paper</c>.
/// Scope: every <c>*.razor.css</c> under Components; the files in <see cref="Exempt"/> are not bands over a gradient and say why.
/// </summary>
public sealed class StickyBandFaceGuardTests
{
    private static readonly Regex Rule = new(@"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}", RegexOptions.Compiled);

    // The flat tokens a TOP band must not paint with, and a bottom band must not paint with except the ends of the gradient it sits on.
    private static readonly string[] FlatTokens = ["--paper-2", "--paper", "--sheet-top", "--sheet-bottom", "--bg-top", "--bg-mid", "--bg-bottom"];

    private static readonly IReadOnlySet<string> Exempt = new HashSet<string>(StringComparer.Ordinal)
    {
        // The public landing's own nav: translucent over a page whose ground is flat --paper, not over the app gradient.
        "../../FlowOS.Web.UI/Components/Layout/LandingLayout.razor.css",
    };

    [Fact]
    public void ABandPinnedToTheTop_IsNotPaintedWithAFlatToken()
    {
        var css = ".a { position: sticky; top: 0; background: var(--paper); } .b { position: sticky; top: 0; background: linear-gradient(var(--sheet-top), transparent); }";

        Assert.Equal(2, Breaches("x.css", css).Count);
    }

    [Fact]
    public void TheHostsFace_AndThePagesGradient_AreAllowedOnATopBand()
    {
        var css = """
            .a { position: sticky; top: 0; background: var(--key-face-fill), var(--paper); }
            .b { position: sticky; top: 0; background: linear-gradient(var(--sticky-face, var(--sheet-top)) calc(100% - 10px), transparent); }
            .d { position: sticky; top: 0; background: var(--paper) var(--bg-grad) fixed; }
            .c { position: sticky; top: 0; z-index: 2; }
            """;

        Assert.Empty(Breaches("x.css", css));
    }

    [Fact]
    public void ABandPinnedToTheBottom_MayTakeTheEndOfTheGradient_ButNotPaper()
    {
        var css = ".a { position: sticky; bottom: 0; background: var(--sheet-bottom); } .b { position: sticky; bottom: 0; background: linear-gradient(to bottom, transparent, var(--bg-bottom) 18px); } .c { position: sticky; bottom: 0; background: var(--paper); }";

        Assert.Single(Breaches("x.css", css));
    }

    [Fact]
    public void NoStickyBandInComponents_IsPaintedWithAFlatFace()
    {
        var components = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");
        var breaches = WebSources.Enumerate(components, "*.razor.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f =>
            {
                var rel = Path.GetRelativePath(components, f).Replace('\\', '/');
                return Exempt.Contains(rel) ? [] : Breaches(rel, File.ReadAllText(WebSources.Resolve(f)));
            })
            .ToList();

        Assert.True(breaches.Count == 0,
            "D52-K6f — a sticky band is painted with the face of the surface beneath it (--key-face-fill on a page, --sticky-face set by the host in a sheet or panel; a bottom band may take --sheet-bottom / --bg-bottom), never a flat token:\n"
            + string.Join('\n', breaches));
    }

    // #9923 — a sticky offset is measured from the scroller's content box, so `top: 0` pins a head one host top padding BELOW the host's top edge and the list shows above it.
    // The head reaches up over that padding through `--sticky-pad-top`, and every host that scrolls a SheetListFrame and pads its top says how much.
    [Theory]
    [InlineData("Components/Shared/FlowSheetPanel.razor.css", 2)]
    [InlineData("Components/Shared/FlowMasterDetail.razor.css", 1)]
    [InlineData("Components/Shared/Settings/LeaderDetailFrame.razor.css", 1)]
    public void EveryHostOfAPinnedListHead_SaysHowFarTheHeadReachesOverItsTopPadding(string hostCss, int minimum)
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var head = File.ReadAllText(WebSources.Resolve(Path.Combine(webRoot, "Components", "Shared", "SheetListFrame.razor.css")));
        Assert.Contains("top: calc(-1 * var(--sticky-pad-top", head, StringComparison.Ordinal);
        Assert.Contains("margin-block-start: calc(-1 * var(--sticky-pad-top", head, StringComparison.Ordinal);

        var host = File.ReadAllText(WebSources.Resolve(Path.Combine(webRoot, hostCss)));
        Assert.True(Regex.Matches(host, @"--sticky-pad-top\s*:").Count >= minimum, $"{hostCss} pads its top and scrolls a pinned list head: it must set --sticky-pad-top (at least {minimum}x).");
    }

    private static List<string> Breaches(string file, string css)
    {
        var withoutComments = Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        var result = new List<string>();
        foreach (Match m in Rule.Matches(withoutComments))
        {
            var body = m.Groups["body"].Value;
            if (!Regex.IsMatch(body, @"position\s*:\s*sticky"))
                continue;

            var bottom = Regex.IsMatch(body, @"(^|[;\s])bottom\s*:") && !Regex.IsMatch(body, @"(^|[;\s])top\s*:");
            foreach (Match bg in Regex.Matches(body, @"background(?:-color)?\s*:\s*(?<v>[^;]+)"))
            {
                // The host's own face, and the page's gradient (--key-face-fill, or --bg-grad fixed) with a base colour under it, are the faces this rule asks for.
                var value = bg.Groups["v"].Value.Replace("var(--sticky-face, var(--sheet-top))", "var(--sticky-face)");
                if (value.Contains("--key-face-fill", StringComparison.Ordinal) || value.Contains("var(--bg-grad)", StringComparison.Ordinal))
                    value = value.Replace("var(--paper)", string.Empty);

                var flat = FlatTokens.Where(t => value.Contains($"var({t})", StringComparison.Ordinal))
                    .Where(t => !(bottom && t is "--sheet-bottom" or "--bg-bottom"))
                    .ToList();
                if (flat.Count > 0)
                    result.Add($"{file}: `{m.Groups["sel"].Value.Trim().Split('\n').Last().Trim()}` paints {string.Join(", ", flat)}");
            }
        }
        return result;
    }

    private static string FindRepoRoot()
    {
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
