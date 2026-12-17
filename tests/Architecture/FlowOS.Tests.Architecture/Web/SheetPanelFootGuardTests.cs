using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #11653 — a sheet that puts its keys over the dock (<c>Dock.EnterOver</c>) and draws a <c>FlowSheet</c> of its own has NO key from 768 px up
/// unless it draws <c>FlowPanelActions</c>: the shared dock is not drawn there. Eight sheets of «Потребує дії» shipped that way — a host on a
/// desktop could not accept a payment from the row — while every phone check passed. The trap was written down (#9482) and still repeated, so the
/// source is held to it.
/// </summary>
public sealed class SheetPanelFootGuardTests
{
    private static readonly string Components = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    private static readonly Regex Comment = new(@"@\*.*?\*@", RegexOptions.Singleline | RegexOptions.Compiled);

    // A sheet shown to need no foot at desktop width, with the reason. Empty since #11660: the twelve that were not yet checked were each opened at 768 and 1440 px, none had a key without it, and all draw FlowPanelActions.
    private static readonly Dictionary<string, string> NeedsNoFoot = new(StringComparer.Ordinal);

    private static List<string> SheetsWithoutAFoot() =>
        Directory.EnumerateFiles(Components, "*.razor", SearchOption.AllDirectories)
            .Where(file =>
            {
                var source = Comment.Replace(File.ReadAllText(file), string.Empty);
                return source.Contains("Dock.EnterOver(", StringComparison.Ordinal)
                    && source.Contains("<FlowSheet", StringComparison.Ordinal)
                    && !source.Contains("<FlowPanelActions", StringComparison.Ordinal);
            })
            .Select(file => Path.GetFileName(file))
            .Order(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void ASheetThatPutsItsKeysOverTheDock_DrawsThemAtDesktopWidthToo()
    {
        Assert.Equal(NeedsNoFoot.Keys.Order(StringComparer.Ordinal), SheetsWithoutAFoot());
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
