using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class ProcessAuditCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner        = CommandHelper.Resolve(args, "--owner",          config.Repository.Owner);
        var repo         = CommandHelper.Resolve(args, "--repo",           config.Repository.Name);
        var project      = CommandHelper.Resolve(args, "--project",        config.Project.Title);
        var backlogMap   = CommandHelper.Resolve(args, "--backlog-map",    config.Paths.BacklogMap,      "scripts/github/backlog-map.flowos.json");
        var templates    = CommandHelper.Resolve(args, "--issue-templates",config.Paths.IssueTemplates, ".github/ISSUE_TEMPLATE");
        var fieldMap     = CommandHelper.Resolve(args, "--field-map",      config.Paths.ProjectFieldMap, "scripts/github/project-fields.flowos.json");
        var outDir       = CommandHelper.Resolve(args, "--out",            config.Paths.OutputRoot,      ".tmp/flowos");

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner and --repo. Provide via args or scripts/github/flowos-github.config.json.");
            return 1;
        }

        Console.WriteLine($"Process audit (report-only): {owner}/{repo}");

        var operation = provider.GetRequiredService<ProcessAuditOperation>();
        var result = await operation.ExecuteAsync(
            new ProcessAuditParams(
                new GitHubRepositoryRef(owner, repo),
                new LocalRulesReaderOptions
                {
                    IssueTemplatesDirectory = templates!,
                    BacklogMapPath = backlogMap!,
                },
                project,
                fieldMap!,
                outDir!),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Process audit failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;

        foreach (var warning in report.Warnings)
            Console.WriteLine($"[WARN] {warning}");

        Console.WriteLine();
        Console.WriteLine("Backlog:");
        Console.WriteLine($"  Drift errors:    {report.BacklogDriftErrors}");
        Console.WriteLine($"  Relation issues: {report.BacklogRelationIssues} manual-only");
        Console.WriteLine();
        Console.WriteLine("Project fields:");
        Console.WriteLine($"  Missing:         {report.FieldMissingCount}");
        Console.WriteLine($"  Mismatch:        {report.FieldMismatchCount}");
        Console.WriteLine($"  Safe to apply:   {report.FieldSafeToApply}");
        Console.WriteLine($"  Manual only:     {report.FieldManualOnly}");

        Directory.CreateDirectory(outDir!);
        var summaryMdPath   = Path.Combine(outDir!, "process-audit-summary.md");
        var summaryJsonPath = Path.Combine(outDir!, "process-audit-summary.json");

        await File.WriteAllTextAsync(summaryMdPath,   RenderMarkdown(report)).ConfigureAwait(false);
        await File.WriteAllTextAsync(summaryJsonPath, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);

        Console.WriteLine();
        Console.WriteLine($"Summary: {summaryMdPath}");
        Console.WriteLine("This was a report-only run. No GitHub mutations were performed.");

        if (report.FieldSafeToApply > 0)
            Console.WriteLine($"  {report.FieldSafeToApply} field value(s) are safe to apply: flowos-github project fields detect → plan → apply --confirm");

        return 0; // Always exits 0 — audit mode is report-only.
    }

    private static string RenderMarkdown(ProcessAuditReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Process Audit Report");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt}");
        sb.AppendLine($"**Repository:** {report.Owner}/{report.Repository}");
        sb.AppendLine($"**Mode:** Report-only (no mutations performed)");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Area | Metric | Count |");
        sb.AppendLine("|------|--------|-------|");
        sb.AppendLine($"| Backlog | Drift errors | {report.BacklogDriftErrors} |");
        sb.AppendLine($"| Backlog | Relation issues (manual-only) | {report.BacklogRelationIssues} |");
        sb.AppendLine($"| Project Fields | Missing (inferrable from metadata) | {report.FieldMissingCount} |");
        sb.AppendLine($"| Project Fields | Mismatch (conflicts existing value) | {report.FieldMismatchCount} |");
        sb.AppendLine($"| Project Fields | Safe to apply | {report.FieldSafeToApply} |");
        sb.AppendLine($"| Project Fields | Manual only | {report.FieldManualOnly} |");
        sb.AppendLine();

        if (report.Warnings.Count > 0)
        {
            sb.AppendLine("## Warnings");
            sb.AppendLine();
            foreach (var w in report.Warnings)
                sb.AppendLine($"- {w}");
            sb.AppendLine();
        }

        if (report.FieldSafeToApply > 0)
        {
            sb.AppendLine("## Next Steps — Safe Field Sync");
            sb.AppendLine();
            sb.AppendLine($"{report.FieldSafeToApply} Project field value(s) can be synced from issue metadata.");
            sb.AppendLine();
            sb.AppendLine("```sh");
            sb.AppendLine($"flowos-github project fields detect --owner {report.Owner} --repo {report.Repository}");
            sb.AppendLine("flowos-github project fields plan");
            sb.AppendLine("# Review the plan, then:");
            sb.AppendLine("flowos-github project fields apply --confirm");
            sb.AppendLine("```");
            sb.AppendLine();
        }

        sb.AppendLine("---");
        sb.AppendLine("> **Note:** This is a read-only audit report. No mutations were performed.");

        return sb.ToString();
    }
}
