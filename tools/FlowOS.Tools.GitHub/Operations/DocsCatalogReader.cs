using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Operations;

/// <summary>
/// Reads the documentation discovery map (<c>docs/README.md</c>) into a catalog of (path, description)
/// entries. Each entry is a bullet of the form <c>- `area/file.md` — description</c>. A missing file
/// yields an empty catalog (no-op) rather than an error.
/// </summary>
internal static class DocsCatalogReader
{
    private static readonly Regex EntryPattern = new(@"^- `([^`]+)`\s*[—-]\s*(.+)$", RegexOptions.Compiled);

    public static IReadOnlyList<DocEntry> Read(string readmePath)
    {
        if (!File.Exists(readmePath))
            return Array.Empty<DocEntry>();

        var entries = new List<DocEntry>();
        foreach (var rawLine in File.ReadAllLines(readmePath))
        {
            var match = EntryPattern.Match(rawLine.Trim());
            if (!match.Success)
                continue;

            var path = match.Groups[1].Value.Trim();
            if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                continue;

            var normalizedPath = path.StartsWith("docs/", StringComparison.OrdinalIgnoreCase) ? path : "docs/" + path;
            entries.Add(new DocEntry(normalizedPath, match.Groups[2].Value.Trim()));
        }

        return entries;
    }
}
