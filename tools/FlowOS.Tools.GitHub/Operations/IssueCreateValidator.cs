namespace FlowOS.Tools.GitHub.Operations;

/// <summary>
/// Pre-create validation for new issues. Mirrors the required-field rules enforced by
/// issue-process.yml so creation through the tool cannot produce an issue that the
/// downstream governance workflow would immediately flag. The <c>domain:*</c> requirement
/// is load-bearing: Owner Role inference (and therefore subagent routing) depends on it.
/// </summary>
internal static class IssueCreateValidator
{
    public static IReadOnlyList<string> Validate(string? title, IReadOnlyList<string> labels, string? milestone)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(title))
            errors.Add("Title is required (--title).");

        if (!HasPrefixedLabel(labels, "type:"))
            errors.Add("A 'type:*' label is required (e.g. type:feature, type:task, type:bug, type:chore).");

        if (!HasPrefixedLabel(labels, "priority:p"))
            errors.Add("A 'priority:P*' label is required (e.g. priority:P2).");

        if (string.IsNullOrWhiteSpace(milestone))
            errors.Add("A milestone is required (--milestone).");

        if (!HasPrefixedLabel(labels, "domain:"))
            errors.Add("A 'domain:*' label is required so Owner Role inference works (see docs/process/context-routing.md).");

        if (HasLabel(labels, "type:bug") && !HasPrefixedLabel(labels, "severity:s"))
            errors.Add("Bugs require a 'severity:S*' label (e.g. severity:S2).");

        return errors;
    }

    private static bool HasPrefixedLabel(IReadOnlyList<string> labels, string prefix)
        => labels.Any(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static bool HasLabel(IReadOnlyList<string> labels, string name)
        => labels.Any(l => l.Equals(name, StringComparison.OrdinalIgnoreCase));
}
