using FlowOS.Tests.Architecture.Web;
namespace FlowOS.Tests.Architecture;

// #5860 — every font under wwwroot/fonts is self-hosted, and a woff2 the browser downloads from our
// origin is REDISTRIBUTION. The SIL OFL requires the copyright notice and licence text to travel with
// the files when that happens, and #1080 will ship this whole tree to anyone who clones it.
//
// The gap this closes was never a decision to skip attribution. Five families accumulated over four
// issues (#606, #4976, #5003, #5855) and no step in adding one ever mentioned a licence — so the tree
// arrived at five unattributed families with a five-line NOTICE that did not mention fonts at all.
// A README saying "add the notice too" would be the same shape of protection that already failed:
// something a busy author does not read. This is the instrument that makes the omission fail a build.
//
// The FIRST assertion is the load-bearing one, and it is deliberately keyed on the FILE rather than on
// the stylesheet. Two of the five families are invisible to a scan of `font-family` declarations:
// Onest and Spectral are both served under a *Zen* family name via unicode-range (#5003 / #5855), so a
// guard that parsed the CSS for family names would report full coverage while two unattributed fonts
// sat in the directory. The bytes on disk are what gets redistributed, so the bytes are what is
// counted.
public sealed class FontAttributionGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private const string FontsDir = "src/Web/FlowOS.Web/wwwroot/fonts";

    // Filename prefix -> the family name NOTICE must spell, and the licence text that covers it.
    // Zen Kaku Gothic New and Antique share one entry's licence file because they are one upstream
    // project with one copyright line; Zen Old Mincho is a separate project with its own year.
    private static readonly (string Prefix, string Family, string LicenceFile)[] Bundled =
    [
        ("zen-kaku-gothic-new-", "Zen Kaku Gothic New", "ZenKakuGothic-OFL.txt"),
        ("zen-kaku-gothic-antique-", "Zen Kaku Gothic Antique", "ZenKakuGothic-OFL.txt"),
        ("zen-old-mincho-", "Zen Old Mincho", "ZenOldMincho-OFL.txt"),
        ("onest-", "Onest", "Onest-OFL.txt"),
        ("spectral-", "Spectral", "Spectral-OFL.txt"),
        ("cormorant-garamond-", "Cormorant Garamond", "Cormorant-OFL.txt"),
        ("golos-text-", "Golos Text", "GolosText-OFL.txt"),
    ];

    [Fact]
    public void EveryBundledFontFileBelongsToAnAttributedFamily()
    {
        var unattributed = FontFiles()
            .Where(file => !Bundled.Any(b => Path.GetFileName(file).StartsWith(b.Prefix, StringComparison.Ordinal)))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            unattributed.Count == 0,
            "[FONT-001] These font files match no attributed family, so they would be redistributed with "
            + "no copyright notice and no licence text (#5860). Add the family to `Bundled` in this test, "
            + "to NOTICE, and put its licence text in wwwroot/fonts/licenses/:\n  "
            + string.Join("\n  ", unattributed));
    }

    [Fact]
    public void EveryAttributedFamilyIsNamedInNotice()
    {
        var notice = File.ReadAllText(Path.Combine(RepoRoot, "NOTICE"));

        var absent = Bundled
            .Where(b => !notice.Contains(b.Family, StringComparison.Ordinal))
            .Select(b => b.Family)
            .ToList();

        Assert.True(
            absent.Count == 0,
            "[FONT-002] NOTICE does not name these bundled font families:\n  " + string.Join("\n  ", absent));
    }

    [Fact]
    public void EveryLicenceTextIsPresentAndCarriesItsCopyrightLine()
    {
        var problems = new List<string>();

        foreach (var licence in Bundled.Select(b => b.LicenceFile).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var path = Path.Combine(RepoRoot, FontsDir, "licenses", licence);
            if (!File.Exists(path))
            {
                problems.Add($"{licence} — missing");
                continue;
            }

            // The OFL requires the COPYRIGHT NOTICE to be preserved, not merely the licence body — and
            // the three Zen files' bodies are identical, so the copyright line is the only part that
            // distinguishes them. A file truncated to the boilerplate would look fine by length alone.
            var first = File.ReadLines(path).FirstOrDefault() ?? string.Empty;
            if (!first.StartsWith("Copyright ", StringComparison.Ordinal))
                problems.Add($"{licence} — first line is not a copyright notice: \"{first}\"");
        }

        Assert.True(problems.Count == 0, "[FONT-003] Licence texts under wwwroot/fonts/licenses/:\n  " + string.Join("\n  ", problems));
    }

    [Fact]
    public void NoLicenceTextIsOrphaned()
    {
        var dir = Path.Combine(RepoRoot, FontsDir, "licenses");
        var referenced = Bundled.Select(b => b.LicenceFile).ToHashSet(StringComparer.Ordinal);

        var orphans = WebSources.Enumerate(dir, "*.txt")
            .Select(Path.GetFileName)
            .Where(name => name is not null && !referenced.Contains(name))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            orphans.Count == 0,
            "[FONT-004] These licence texts cover no bundled family — a font was removed and its notice "
            + "left behind, which misstates what this product redistributes:\n  " + string.Join("\n  ", orphans));
    }

    [Fact]
    public void TheGuardIsActuallyLookingAtFonts()
    {
        // The control. Every assertion above is of the form "nothing is wrong", and each would pass just
        // as quietly against an empty directory or a mistyped path. This one fails instead.
        var files = FontFiles().ToList();

        Assert.True(
            files.Count >= 30,
            $"[FONT-000] Expected the bundled font set under {FontsDir}, found {files.Count} .woff2 files. "
            + "Either the fonts moved or this guard is pointed at the wrong directory — in which case every "
            + "other assertion in this class is passing on an empty set.");

        Assert.True(
            Bundled.All(b => files.Any(f => Path.GetFileName(f).StartsWith(b.Prefix, StringComparison.Ordinal))),
            "[FONT-000] A family listed in `Bundled` has no files on disk. The table has drifted from the "
            + "directory, so FONT-001 is checking against families that are no longer shipped.");
    }

    private static IEnumerable<string> FontFiles() =>
        WebSources.Enumerate(Path.Combine(RepoRoot, FontsDir), "*.woff2", SearchOption.TopDirectoryOnly);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
