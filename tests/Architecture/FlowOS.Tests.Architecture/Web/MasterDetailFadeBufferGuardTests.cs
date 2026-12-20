using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #4775 (following #2411) — the narrow sheet's master band fades a row to fully transparent before
/// the sheet's own hard top edge arrives, so a covered row is never partially legible right where the
/// rounded corner cuts across it. #2411 measured one row shape and set the transparent point at 75%,
/// leaving only ~25% of the band as a genuine zero-visibility buffer; reproduced live with a taller row
/// whose own text still sat mid-fade at that boundary — the same defect shape #2411 fixed, for a
/// different row height. This guard holds a floor on the buffer itself (`transparent` at ≤60% of the
/// band) rather than a single row measurement, so a future one-off tuning can't silently shrink it back
/// under the ~25% margin that already failed once.
/// </summary>
public sealed class MasterDetailFadeBufferGuardTests
{
    private static readonly string MasterDetailCss = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowMasterDetail.razor.css");

    private static readonly Regex MaskGradient =
        new(@"mask:\s*linear-gradient\(to bottom,\s*#000\s*(\d+)%,\s*transparent\s*(\d+)%\)", RegexOptions.Compiled);

    [Fact]
    public void MasterFadeMask_ReachesFullyTransparent_WellBeforeTheSheetEdge()
    {
        var css = File.ReadAllText(MasterDetailCss);
        var matches = MaskGradient.Matches(css);

        Assert.True(matches.Count > 0, "No `mask: linear-gradient(to bottom, #000 X%, transparent Y%)` rule found in FlowMasterDetail.razor.css.");

        foreach (Match m in matches)
        {
            var transparentAt = int.Parse(m.Groups[2].Value);
            Assert.True(transparentAt <= 60,
                $"The master band's mask reaches `transparent` at {transparentAt}%, leaving only " +
                $"{100 - transparentAt}% of the band as a dead buffer before the sheet's hard edge — " +
                "the exact margin that already proved too thin once (#2411) and again for a taller row " +
                "(#4775). Keep `transparent` at 60% or earlier.");
        }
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
