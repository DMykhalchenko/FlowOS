using System.Text;
using FlowOS.Tools.ContextIndex.Common;
using FlowOS.Tools.ContextIndex.Models;

namespace FlowOS.Tools.ContextIndex.Operations;

public sealed record BuildContextGuideCommand(FlowOSContextIndex Index);

public sealed class BuildContextGuideOperation
{
    private static readonly string[] WorkflowOrder =
    [
        "architecture-review",
        "domain-design",
        "issue-planning",
        "pr-review",
        "testing-governance",
        "github-governance",
        "implementation-planning",
        "context-routing",
    ];

    private static readonly Dictionary<string, string> WorkflowHeadings = new()
    {
        ["architecture-review"] = "Architecture Review",
        ["domain-design"] = "Domain Design",
        ["issue-planning"] = "Issue Planning",
        ["pr-review"] = "PR Review",
        ["testing-governance"] = "Testing Governance",
        ["github-governance"] = "GitHub Governance",
        ["implementation-planning"] = "Implementation Planning",
        ["context-routing"] = "Context Routing",
    };

    public Result<string> Execute(BuildContextGuideCommand command)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Context Guide");
        sb.AppendLine();
        sb.AppendLine($"Generated: {command.Index.GeneratedAt}");
        sb.AppendLine();
        sb.AppendLine("Load the files listed under the relevant workflow before starting a task.");
        sb.AppendLine("Priority: **rank 1** = canonical source of truth. Load rank 1 files first.");
        sb.AppendLine();

        foreach (var workflow in WorkflowOrder)
        {
            var relevant = command.Index.Entries
                .Where(e => e.RelevantTo.Contains(workflow, StringComparer.OrdinalIgnoreCase))
                .OrderBy(e => e.SourceOfTruthRank)
                .ThenBy(e => e.Path)
                .ToArray();

            if (relevant.Length == 0)
                continue;

            sb.AppendLine($"## {WorkflowHeadings[workflow]}");
            sb.AppendLine();
            sb.AppendLine("| Rank | Kind | Path | Title |");
            sb.AppendLine("|------|------|------|-------|");

            foreach (var entry in relevant)
            {
                var title = entry.Title.Replace("|", "\\|");
                var path = entry.Path.Replace("|", "\\|");
                sb.AppendLine($"| {entry.SourceOfTruthRank} | {entry.Kind} | `{path}` | {title} |");
            }

            sb.AppendLine();
        }

        if (command.Index.Warnings.Count > 0)
        {
            sb.AppendLine("## Warnings");
            sb.AppendLine();
            foreach (var warning in command.Index.Warnings)
                sb.AppendLine($"- {warning}");
            sb.AppendLine();
        }

        return Result<string>.Success(sb.ToString());
    }
}
