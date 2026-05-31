using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Services;

/// <summary>
/// Parses body-mirror parent relation lines from GitHub issue bodies.
/// Canonical format: "Parent relation: #123" or "Parent relation: https://github.com/owner/repo/issues/123"
/// This is the single authoritative implementation used by both relation repair and drift detection.
/// </summary>
internal static class RelationBodyMirrorParser
{
    private static readonly Regex UrlPattern =
        new(@"https://github\.com/([^/\s]+)/([^/\s]+)/issues/(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Returns all parent relations found in the issue body.
    /// Each result contains (parentIssueNumber, ownerLowerCase, repoLowerCase).
    /// Short-form references (#123) are resolved against defaultOwner/defaultRepo.
    /// </summary>
    public static IReadOnlyList<(int ParentNumber, string Owner, string Repo)> Parse(
        string body, string defaultOwner, string defaultRepo)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return Array.Empty<(int, string, string)>();
        }

        var results = new List<(int, string, string)>();

        foreach (var line in body.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("Parent relation:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = trimmed.Substring("Parent relation:".Length).Trim();

            var urlMatch = UrlPattern.Match(value);
            if (urlMatch.Success)
            {
                results.Add((
                    int.Parse(urlMatch.Groups[3].Value),
                    urlMatch.Groups[1].Value.ToLowerInvariant(),
                    urlMatch.Groups[2].Value.ToLowerInvariant()));
                continue;
            }

            if (value.StartsWith("#") && int.TryParse(value.AsSpan(1), out var shortNumber))
            {
                results.Add((shortNumber, defaultOwner.ToLowerInvariant(), defaultRepo.ToLowerInvariant()));
            }
        }

        return results;
    }
}
