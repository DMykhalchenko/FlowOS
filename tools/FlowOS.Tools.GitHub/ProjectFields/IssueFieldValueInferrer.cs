namespace FlowOS.Tools.GitHub.ProjectFields;

public static class IssueFieldValueInferrer
{
    public static Dictionary<string, string> Infer(IReadOnlyList<string> labels, string? milestone, string? body)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var priorityLabel = labels.FirstOrDefault(l => l.StartsWith("priority:P", StringComparison.OrdinalIgnoreCase));
        if (priorityLabel is not null)
            result["Priority"] = priorityLabel["priority:".Length..];

        var sizeLabel = labels.FirstOrDefault(l => l.StartsWith("size:", StringComparison.OrdinalIgnoreCase));
        if (sizeLabel is not null)
            result["Size"] = sizeLabel["size:".Length..].ToUpperInvariant();

        var domainLabel = labels.FirstOrDefault(l => l.StartsWith("domain:", StringComparison.OrdinalIgnoreCase));
        if (domainLabel is not null)
        {
            var raw = domainLabel["domain:".Length..];
            result["Domain"] = raw.Length > 0 ? char.ToUpperInvariant(raw[0]) + raw[1..] : raw;
        }

        var typeLabel = labels.FirstOrDefault(l => l.StartsWith("type:", StringComparison.OrdinalIgnoreCase));
        if (typeLabel is not null)
        {
            var raw = typeLabel["type:".Length..];
            result["Work Type"] = raw.Length > 0 ? char.ToUpperInvariant(raw[0]) + raw[1..] : raw;
        }

        if (!string.IsNullOrWhiteSpace(milestone))
            result["Target Milestone"] = milestone;

        var traceIds = ExtractTraceIds(body);
        if (traceIds is not null)
            result["Trace IDs"] = traceIds;

        return result;
    }

    public static string? ExtractTraceIds(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        foreach (var line in body.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("Trace IDs:", StringComparison.OrdinalIgnoreCase))
                continue;

            var value = trimmed["Trace IDs:".Length..].Trim();
            if (string.IsNullOrWhiteSpace(value)
                || value.Equals("TRC-TBD", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("N/A", StringComparison.OrdinalIgnoreCase))
                return null;

            return value;
        }

        return null;
    }
}
