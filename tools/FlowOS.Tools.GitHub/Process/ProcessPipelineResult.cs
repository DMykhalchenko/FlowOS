namespace FlowOS.Tools.GitHub.Process;

public sealed record ProcessPipelineResult(
    IReadOnlyList<ProcessFinding> Applied,
    IReadOnlyList<ProcessFinding> PendingConfirm,
    IReadOnlyList<ProcessFinding> ManualOnly)
{
    public bool IsClean => PendingConfirm.Count == 0 && ManualOnly.Count == 0;

    /// <summary>0 = clean, 1 = tool error (not returned here), 2 = findings require human action.</summary>
    public int ExitCode => IsClean ? 0 : 2;

    public string ToMarkdownSummary(string subject)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"## FlowOS Process Result — {subject}");
        sb.AppendLine();

        if (Applied.Count > 0)
        {
            sb.AppendLine("### ✅ Applied automatically");
            foreach (var f in Applied)
                sb.AppendLine($"- **{f.Code}**: {f.Message}");
            sb.AppendLine();
        }

        if (PendingConfirm.Count > 0)
        {
            sb.AppendLine("### ⚠️ Requires confirmation (`--confirm`)");
            foreach (var f in PendingConfirm)
            {
                sb.AppendLine($"- **{f.Code}**: {f.Message}");
                if (f.RecommendedFix is not null)
                    sb.AppendLine($"  - Fix: {f.RecommendedFix}");
            }
            sb.AppendLine();
        }

        if (ManualOnly.Count > 0)
        {
            sb.AppendLine("### ❌ Requires human action");
            foreach (var f in ManualOnly)
            {
                sb.AppendLine($"- **{f.Code}**: {f.Message}");
                if (f.RecommendedFix is not null)
                    sb.AppendLine($"  - Fix: {f.RecommendedFix}");
            }
            sb.AppendLine();
        }

        if (IsClean && Applied.Count == 0)
            sb.AppendLine("All checks passed. No findings.");

        return sb.ToString();
    }
}
