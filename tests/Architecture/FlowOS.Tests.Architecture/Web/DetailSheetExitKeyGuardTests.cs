using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #2910 — the detail-sheet family's exit key is «Назад» (`back-arrow`), built by ONE shared factory.
///
/// component-canon §6b: every detail-sheet member is reached by drilling into a feed row
/// (`FlowMasterDetail`), so leaving it is BACK navigation — «Назад» with the `back-arrow` glyph, "never
/// «Закрити»/`close`". `DockKey.Exit(#2491)` was created precisely to replace the copy-pasted
/// `(Localizer["Detail.Close"].Value, "close", CloseAsync)` literal in the four original members — and then
/// SEVEN newer members (ClientDetail, OrderDetail, MembershipDetail, SlotDetail, WaitlistDetail,
/// PractitionerDetail, BookingDetail) silently re-introduced that exact literal, so half the family said
/// «Закрити» while the other half said «Назад» (#2910 audit).
///
/// The rule is structural, not a reminder, because the reminder was the factory's own comment — and it was
/// missed seven times. This guard fails on ANY hand-written `Detail.Close` + `close` exit key: use
/// `DockKey.Exit(Localizer, CloseAsync)`.
/// </summary>
public sealed class DetailSheetExitKeyGuardTests
{
    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    // The forbidden literal: a dock key whose label is Detail.Close AND whose glyph is `close` — the exit
    // anti-pattern. A `close` glyph elsewhere (a status→icon map, a list-row remove ×) is not an exit key and
    // is not matched: the Detail.Close label is what makes it an exit.
    private static readonly Regex CloseExitLiteral =
        new("""Localizer\["Detail\.Close"\]\.Value\s*,\s*"close""", RegexOptions.Compiled);

    [Fact]
    public void NoDetailSheet_HandWritesACloseExitKey_InsteadOfDockKeyExit()
    {
        var offenders = Directory
            .EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories)
            .Where(f => CloseExitLiteral.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(WebRoot, f))
            .OrderBy(x => x)
            .ToList();

        Assert.True(offenders.Count == 0,
            "The detail-sheet family exit key is «Назад» via DockKey.Exit(Localizer, CloseAsync), never a "
            + "hand-written (Localizer[\"Detail.Close\"].Value, \"close\", ...) literal (component-canon §6b, "
            + "#2910). Replace it in:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, offenders.Select(o => "  - " + o)));
    }

    // Keeps the guard above from being a green lie over an empty set (#2387): the family must actually be
    // using the factory, or the scan is checking a rule nobody follows.
    [Fact]
    public void TheFamily_ActuallyUsesTheSharedExitFactory()
    {
        var users = Directory
            .EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories)
            .Count(f => Regex.IsMatch(File.ReadAllText(f), @"\bDockKey\.Exit\s*\("));

        Assert.True(users > 0, "Found no component calling DockKey.Exit — the guard above is scanning a rule "
            + "nobody follows.");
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
