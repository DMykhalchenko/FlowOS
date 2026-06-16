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

        // Phase 2B: Risk from priority label (elevated by cross-cutting labels)
        var riskValue = InferRisk(labels);
        if (riskValue is not null)
            result["Risk"] = riskValue;

        // Phase 2B: lifecycle Status and planning Readiness from status labels.
        var statusValue = InferStatus(labels);
        if (statusValue is not null)
            result["Status"] = statusValue;

        var readinessValue = InferReadiness(labels);
        if (readinessValue is not null)
            result["Readiness"] = readinessValue;

        // Phase 2B: Owner Role from domain label
        var ownerRole = InferOwnerRole(labels);
        if (ownerRole is not null)
            result["Owner Role"] = ownerRole;

        // Phase 2B: Team from domain label
        var team = InferTeam(labels);
        if (team is not null)
            result["Team"] = team;

        var traceIds = ExtractTraceIds(body);
        if (traceIds is not null)
            result["Trace IDs"] = traceIds;

        return result;
    }

    private static readonly HashSet<string> HighRiskCrossCutting =
        new(StringComparer.OrdinalIgnoreCase) { "security", "gdpr", "tenant" };

    private static string? InferRisk(IReadOnlyList<string> labels)
    {
        var priorityLabel = labels.FirstOrDefault(l => l.StartsWith("priority:P", StringComparison.OrdinalIgnoreCase));

        // Cross-cutting labels elevate risk to at least Medium.
        bool hasHighRiskCrossCutting = labels.Any(l => HighRiskCrossCutting.Contains(l));

        string? baseRisk = priorityLabel switch
        {
            not null when priorityLabel.EndsWith("P0", StringComparison.OrdinalIgnoreCase) => "High",
            not null when priorityLabel.EndsWith("P1", StringComparison.OrdinalIgnoreCase) => "Medium",
            not null => "Low",
            _ => null,
        };

        if (baseRisk is null && !hasHighRiskCrossCutting)
            return null;

        if (hasHighRiskCrossCutting)
        {
            return baseRisk switch
            {
                "Low" or null => "Medium",
                _ => baseRisk,
            };
        }

        return baseRisk;
    }

    private static string? InferReadiness(IReadOnlyList<string> labels)
    {
        if (labels.Any(l => l.Equals("status:blocked", StringComparison.OrdinalIgnoreCase)))
            return "Blocked";
        if (labels.Any(l => l.Equals("status:in-progress", StringComparison.OrdinalIgnoreCase)))
            return null;
        if (labels.Any(l => l.Equals("status:ready", StringComparison.OrdinalIgnoreCase)))
            return "Ready";
        if (labels.Any(l => l.Equals("status:needs-info", StringComparison.OrdinalIgnoreCase)))
            return "Needs Info";
        if (labels.Any(l => l.Equals("status:deferred", StringComparison.OrdinalIgnoreCase)))
            return "Needs Refinement";
        // No status label — no signal to infer from; leave the field alone.
        return null;
    }

    private static string? InferStatus(IReadOnlyList<string> labels)
    {
        if (labels.Any(l => l.Equals("status:blocked", StringComparison.OrdinalIgnoreCase)))
            return "Blocked";
        if (labels.Any(l => l.Equals("status:in-progress", StringComparison.OrdinalIgnoreCase)))
            return "In Progress";
        if (labels.Any(l => l.Equals("status:ready", StringComparison.OrdinalIgnoreCase)))
            return "Ready";
        return null;
    }

    private static string? InferOwnerRole(IReadOnlyList<string> labels)
    {
        var domainLabel = labels.FirstOrDefault(l => l.StartsWith("domain:", StringComparison.OrdinalIgnoreCase));
        if (domainLabel is null)
            return null;

        var domain = domainLabel["domain:".Length..];
        return domain.ToLowerInvariant() switch
        {
            "platform" or "auth" or "security" => "Platform Engineer",
            "architecture"                      => "Architect",
            "quality"                           => "QA/Test Engineer",
            "documentation"                     => "Technical Writer",
            "project-management"                => "Delivery Owner",
            "scheduling" or "booking" or "attendance" or "memberships" or "crm"
                or "payments" or "notifications" or "gamification" or "shop"
                or "analytics" or "ui" or "integrations"
                or "trust" or "practitioner" or "relationships"
                or "telegram" or "telegram-bot" or "telegram-miniapp"  => "Domain Engineer",
            _ => null,
        };
    }

    private static string? InferTeam(IReadOnlyList<string> labels)
    {
        var domainLabel = labels.FirstOrDefault(l => l.StartsWith("domain:", StringComparison.OrdinalIgnoreCase));
        if (domainLabel is null)
            return null;

        var domain = domainLabel["domain:".Length..];
        return domain.ToLowerInvariant() switch
        {
            "platform" or "architecture" or "auth" or "security" => "Platform",
            "quality"                                             => "Quality",
            "documentation"                                       => "Documentation",
            "project-management"                                  => "Governance",
            "scheduling" or "booking" or "attendance" or "memberships" or "crm"
                or "payments" or "notifications" or "gamification" or "shop"
                or "analytics" or "ui" or "integrations"
                or "trust" or "practitioner" or "relationships"
                or "telegram" or "telegram-bot" or "telegram-miniapp" => "Product",
            _ => null,
        };
    }

    public static string? ExtractTraceIds(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        var lines = body.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();

            // Inline format: "Trace IDs: TRC-001"
            if (trimmed.StartsWith("Trace IDs:", StringComparison.OrdinalIgnoreCase))
            {
                var value = trimmed["Trace IDs:".Length..].Trim();
                return IsValidTraceIdsValue(value) ? value : null;
            }

            // GitHub form heading format: "## Trace IDs" or "### Trace IDs" — value is on the next non-empty line
            if (trimmed.TrimStart('#').Trim().Equals("Trace IDs", StringComparison.OrdinalIgnoreCase)
                && trimmed.StartsWith("#", StringComparison.Ordinal))
            {
                for (var j = i + 1; j < lines.Length; j++)
                {
                    var next = lines[j].Trim();
                    if (string.IsNullOrWhiteSpace(next))
                        continue;
                    // Stop if we hit another heading
                    if (next.StartsWith("#", StringComparison.Ordinal))
                        break;
                    return IsValidTraceIdsValue(next) ? next : null;
                }
            }
        }

        return null;
    }

    private static bool IsValidTraceIdsValue(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && !value.Equals("TRC-TBD", StringComparison.OrdinalIgnoreCase)
        && !value.StartsWith("TRC-TBD-", StringComparison.OrdinalIgnoreCase)
        && !value.StartsWith("N/A", StringComparison.OrdinalIgnoreCase);
}
