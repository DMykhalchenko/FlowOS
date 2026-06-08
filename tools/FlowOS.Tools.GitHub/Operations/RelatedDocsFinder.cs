using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Operations;

/// <summary>
/// Selects documentation entries related to an issue from a catalog, scoring each entry by
/// overlap with the issue's <c>domain:*</c> area (strong signal) and title keywords (weak signal).
/// Deterministic and dependency-free — the catalog comes from the docs discovery map.
/// </summary>
internal static class RelatedDocsFinder
{
    private const int DefaultMax = 5;
    private const int MinScore = 2;
    private const int DomainTokenWeight = 2;
    private const int TitleTokenWeight = 1;

    private static readonly Regex NonWord = new("[^a-z0-9]+", RegexOptions.Compiled);

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "the", "and", "for", "with", "from", "into", "that", "this", "via",
        "add", "new", "update", "support", "make", "use", "issue", "docs", "flowos",
    };

    public static IReadOnlyList<RelatedDoc> Find(
        IReadOnlyList<string> labels,
        string title,
        IReadOnlyList<DocEntry> catalog,
        int max = DefaultMax)
    {
        if (catalog.Count == 0)
            return Array.Empty<RelatedDoc>();

        var domainTokens = DomainTokens(labels);
        var titleTokens = Tokenize(title);
        if (domainTokens.Count == 0 && titleTokens.Count == 0)
            return Array.Empty<RelatedDoc>();

        var scored = new List<(DocEntry Entry, int Score)>();
        foreach (var entry in catalog)
        {
            var haystack = (entry.Path + " " + entry.Description).ToLowerInvariant();
            var score = 0;
            foreach (var token in domainTokens)
                if (haystack.Contains(token, StringComparison.Ordinal))
                    score += DomainTokenWeight;
            foreach (var token in titleTokens)
                if (haystack.Contains(token, StringComparison.Ordinal))
                    score += TitleTokenWeight;

            if (score >= MinScore)
                scored.Add((entry, score));
        }

        return scored
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Entry.Path, StringComparer.Ordinal)
            .Take(max)
            .Select(s => new RelatedDoc(s.Entry.Path, s.Entry.Description))
            .ToArray();
    }

    public static string? RenderSection(IReadOnlyList<RelatedDoc> docs)
    {
        if (docs.Count == 0)
            return null;

        var sb = new StringBuilder();
        sb.AppendLine("## Related docs");
        sb.AppendLine();
        foreach (var doc in docs)
            sb.AppendLine($"- [`{doc.Path}`]({doc.Path}) — {doc.Description}");

        return sb.ToString().TrimEnd();
    }

    private static IReadOnlyList<string> DomainTokens(IReadOnlyList<string> labels)
    {
        var domain = labels.FirstOrDefault(l => l.StartsWith("domain:", StringComparison.OrdinalIgnoreCase));
        if (domain is null)
            return Array.Empty<string>();

        var area = domain["domain:".Length..].ToLowerInvariant();
        return area.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(token => token.Length >= 3)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static IReadOnlyList<string> Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Array.Empty<string>();

        return NonWord.Split(text.ToLowerInvariant())
            .Where(token => token.Length >= 4 && !StopWords.Contains(token))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }
}
