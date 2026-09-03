using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// #2621 — A DOCK KEY WITH AN ICON NOBODY DREW IS A KEY WITH NO ICON, AND NOTHING SAYS SO.
//
// `FlowIcon` resolves a name in exactly one place: the `@switch` inside `FlowIcon.razor`. The Solar
// registry it falls back to is **intentionally empty** (`docs/ui/icon-registry.solar.reference.json` —
// the canonical set is the bespoke washi glyphs drawn inline). So an unknown name does not throw, does not
// warn, and does not fall back: it renders an **empty `<svg>`**. The key is there, the label is there, and
// the glyph is simply gone.
//
// This is not hypothetical. `ClientDetail` shipped with `"archive"` (#2613) and this pass nearly added
// `"pause"` — neither exists, and both would have rendered a blank. It is the same shape as every other
// defect this repo keeps finding: it compiles, it tests green, and the thing a human looks for is not
// there.
//
// So: every icon a DockKey names must be a glyph FlowIcon can actually draw.
public sealed class DockKeyIconGuardTests
{
    [Fact]
    public void EveryDockKeyIcon_IsAGlyphFlowIconCanDraw()
    {
        var root = FindRepoRoot();
        var known = KnownGlyphs(root);
        Assert.NotEmpty(known);   // if the parse breaks, fail loudly rather than pass vacuously

        var missing = new List<string>();
        // #5025 — the character class carries the underscore. It did not until SlotDetail's «Прибрати з
        // фіду» key named "visibility_off", the first DockKey icon with one: BOTH regexes here stopped at
        // `-`, so the name matched neither side and the guard skipped the key in silence — the exact
        // "compiles, tests green, glyph absent" shape #2621 exists to catch, reproduced inside its own
        // check. Fourteen glyphs FlowIcon can draw were invisible to KnownGlyphs for the same reason, so
        // widening only the DockKey side would have flagged a valid key instead. Both, or neither.
        var dockKey = new Regex(@"new DockKey\(\s*[^,]+,\s*""(?<icon>[a-z0-9_-]+)""", RegexOptions.Compiled);

        foreach (var file in Directory.EnumerateFiles(
                     Path.Combine(root, "src"), "*.razor", SearchOption.AllDirectories))
        {
            foreach (Match m in dockKey.Matches(File.ReadAllText(file)))
            {
                var icon = m.Groups["icon"].Value;
                if (!known.Contains(icon))
                    missing.Add($"  {Path.GetFileName(file)} → \"{icon}\"");
            }
        }

        Assert.True(missing.Count == 0,
            "Dock keys naming an icon FlowIcon cannot draw. An unknown name renders an EMPTY svg — the key "
            + "keeps its label and silently loses its glyph (#2621):"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, missing.Distinct())}");
    }

    // The glyphs FlowIcon can draw = the `case "name":` labels of its switch.
    private static HashSet<string> KnownGlyphs(string root)
    {
        var flowIcon = File.ReadAllText(
            Path.Combine(root, "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowIcon.razor"));

        return [.. Regex.Matches(flowIcon, @"case\s+""(?<name>[a-z0-9_-]+)""\s*:").Select(m => m.Groups["name"].Value)];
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
