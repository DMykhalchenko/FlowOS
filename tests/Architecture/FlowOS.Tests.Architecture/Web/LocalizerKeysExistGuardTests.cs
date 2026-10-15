// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// The net under the E0 resx removal (#7641, owner 2026-10-15): every <c>Localizer["Dotted.Key"]</c> literal the
/// Web project names must exist in some resx. A key that is deleted while code still names it renders as the
/// raw key on the page — and no unit test notices, because the localizer answers with the key itself.
/// </summary>
/// <remarks>
/// What it does NOT see: a key composed at runtime (<c>"Prefix." + x</c>) and a key read by reflection. Those
/// need a rendered-HTML sweep, which needs a container; this guard is the part that runs on every gate.
/// The match is any indexer whose literal starts with a PascalCase segment and has at least one dot, over
/// every <c>.razor</c>/<c>.cs</c> under <c>src/Web</c>; the resources are the neutral (en) resx there.
/// </remarks>
public sealed class LocalizerKeysExistGuardTests
{
    // Known defects, each with its tracking issue. The list is a debt register, not an allowlist of intent:
    // KnownMissing_StillMissing fails the moment an entry is fixed, so the entry cannot outlive the defect.
    private static readonly IReadOnlyDictionary<string, string> KnownMissing = new Dictionary<string, string>
    {
        ["EditContent.Blocks"] = "#7754 — the label above the block editor was never added to AdminResource",
    };

    private static readonly Regex Indexer = new(
        @"\b[A-Za-z_][A-Za-z0-9_]*\[\s*""(?<key>[A-Z][A-Za-z0-9]*(?:\.[A-Za-z0-9_\-]+)+)""",
        RegexOptions.Compiled);

    private static readonly Lazy<HashSet<string>> ResourceKeys = new(() =>
        // The neutral (en) files only: a key that survives only in a .uk.resx is exactly the half-deleted pair
        // this guard exists to catch, and the union with the uk files would hide it.
        Directory.EnumerateFiles(
                Path.Combine(WebRoot(), "Resources"), "*.resx", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".uk.resx", StringComparison.Ordinal))
            .SelectMany(f => XDocument.Load(f).Root!.Elements("data").Select(d => (string)d.Attribute("name")!))
            .ToHashSet(StringComparer.Ordinal));

    private static readonly Lazy<Dictionary<string, string>> UsedKeys = new(() =>
    {
        var used = new Dictionary<string, string>(StringComparer.Ordinal);
        var root = WebRoot();
        foreach (var file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                                 && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            foreach (Match m in Indexer.Matches(File.ReadAllText(file)))
                used.TryAdd(m.Groups["key"].Value, Path.GetRelativePath(root, file));
        }

        return used;
    });

    [Fact]
    public void TheSweep_SeesTheSurface_NotAnEmptyOne()
    {
        // Non-vacuity: zero matches would mean the regex or the root moved, not that nothing is missing.
        Assert.True(ResourceKeys.Value.Count > 1000, $"only {ResourceKeys.Value.Count} resx keys read");
        Assert.True(UsedKeys.Value.Count > 1000, $"only {UsedKeys.Value.Count} localizer literals found");
    }

    [Fact]
    public void EveryLocalizerLiteral_ExistsInAResx()
    {
        var missing = UsedKeys.Value
            .Where(kv => !ResourceKeys.Value.Contains(kv.Key) && !KnownMissing.ContainsKey(kv.Key))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}  ({kv.Value})")
            .ToList();

        Assert.True(
            missing.Count == 0,
            "These localizer keys are named in code but exist in no resx — the page would show the raw key "
            + "(a removed key still in use, or a typo): " + string.Join("; ", missing));
    }

    [Fact]
    public void KnownMissing_StillMissing_SoTheListShrinksWithTheDefect()
    {
        var fixedAlready = KnownMissing.Keys.Where(k => ResourceKeys.Value.Contains(k)).ToList();
        var noLongerUsed = KnownMissing.Keys.Where(k => !UsedKeys.Value.ContainsKey(k)).ToList();

        Assert.True(
            fixedAlready.Count == 0 && noLongerUsed.Count == 0,
            "Remove from KnownMissing — fixed: [" + string.Join(", ", fixedAlready)
            + "], no longer referenced: [" + string.Join(", ", noLongerUsed) + "]");
    }

    private static string WebRoot()
    {
        var env = Environment.GetEnvironmentVariable("REPO_ROOT");
        var current = env is not null && File.Exists(Path.Combine(env, "FlowOS.sln")) ? env : AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return Path.Combine(current, "src", "Web", "FlowOS.Web");
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
