using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// #13702 (D52-K25) — from 1024 px the help key stands in the page's own head, so every page of the app shell must draw it: itself, or through a component it is made of.
// A new page without it would leave a person on a wide screen with no way into help; on a phone the header carries the key for all of them.
public sealed class HelpKeyEveryPageGuardTests
{
    private static readonly string[] AppLayouts = ["MainLayout", "PlatformLayout", "PractitionerGateLayout", "AdminDisciplineGateLayout"];

    private static readonly Dictionary<string, (string Path, string Markup)> Files = Read();

    [Fact]
    public void EveryPageOfTheShell_DrawsTheHelpKeyInItsHead()
    {
        var pages = Files.Where(f => IsShellPage(f.Value)).Select(f => f.Key).ToList();
        Assert.True(pages.Count > 60, $"the scan found {pages.Count} pages — a guard that reads nothing passes");

        var without = pages.Where(p => !Draws(p, []) && !Layouts(Files[p]).Any(l => Draws(l, []))).Order().ToList();
        Assert.True(without.Count == 0, "Draw <FlowHelpKey Head=\"true\" MarkOnly=\"true\" /> in the head of: " + string.Join(", ", without));
    }

    // The main layout draws the PHONE's key, which says nothing of the page's head, so only the layouts above it count.
    private static IEnumerable<string> Layouts((string Path, string Markup) file) =>
        LayoutOf(file) is { } layout && layout != "MainLayout" ? [layout] : [];

    private static bool IsShellPage((string Path, string Markup) file) =>
        Regex.IsMatch(file.Markup, @"^@page\s", RegexOptions.Multiline)
        && (LayoutOf(file) is not { } layout || AppLayouts.Contains(layout))
        && Regex.Replace(file.Markup, @"^@(page|using|inject|attribute|layout|implements|inherits|namespace)\b.*$", string.Empty, RegexOptions.Multiline).Trim().Length > 0;

    private static string? LayoutOf((string Path, string Markup) file)
    {
        var own = Layout(file.Markup);
        for (var dir = Path.GetDirectoryName(file.Path); own is null && dir is not null && dir.Contains($"src{Path.DirectorySeparatorChar}Web", StringComparison.Ordinal); dir = Path.GetDirectoryName(dir))
        {
            var imports = Path.Combine(dir, "_Imports.razor");
            own = File.Exists(imports) ? Layout(File.ReadAllText(imports)) : null;
        }

        return own;
    }

    private static string? Layout(string text) =>
        Regex.Match(text, @"^@layout\s+(?:\w+\.)*(?<n>\w+)", RegexOptions.Multiline) is { Success: true } m ? m.Groups["n"].Value : null;

    private static bool Draws(string name, HashSet<string> seen) =>
        name is "FlowHelpKey" or "FlowHeadActions"
        || (seen.Add(name) && Files.TryGetValue(name, out var file) && Regex.Matches(file.Markup, @"<(?<n>[A-Z]\w+)").Any(m => Draws(m.Groups["n"].Value, seen)));

    // A page that is only code is a redirect: it draws nothing, so it needs no key.
    private static string Markup(string text) =>
        Regex.Replace(Regex.Replace(text, @"@\*.*?\*@", string.Empty, RegexOptions.Singleline), @"^@code\b.*", string.Empty, RegexOptions.Multiline | RegexOptions.Singleline);

    private static Dictionary<string, (string Path, string Markup)> Read()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "FlowOS.sln")))
            root = root.Parent;

        var separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(root!.FullName, "src", "Web"), "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}", StringComparison.Ordinal) && !f.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .Where(f => Path.GetFileName(f) != "_Imports.razor")
            .GroupBy(f => Path.GetFileNameWithoutExtension(f))
            .ToDictionary(g => g.Key, g => (g.First(), string.Join('\n', g.Select(f => Markup(File.ReadAllText(f))))));
    }
}
