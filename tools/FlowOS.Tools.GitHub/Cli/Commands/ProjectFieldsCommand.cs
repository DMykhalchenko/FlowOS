using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.ProjectFields.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class ProjectFieldsCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var sub = args.Length > 2 ? args[2].ToLowerInvariant() : string.Empty;
        return sub switch
        {
            "detect" => await RunDetect(provider, args),
            "plan"   => await RunPlan(provider, args),
            _ => PrintHelp(),
        };
    }

    // ---- detect ----

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static async Task<int> RunDetect(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner      = CommandHelper.Resolve(args, "--owner",      config.Repository.Owner);
        var repo       = CommandHelper.Resolve(args, "--repo",       config.Repository.Name);
        var project    = CommandHelper.Resolve(args, "--project",    config.Project.Title);
        var fieldMap   = CommandHelper.Resolve(args, "--field-map",  config.Paths.ProjectFieldMap,
                             "scripts/github/project-fields.flowos.json");
        var outJson    = CommandHelper.Resolve(args, "--out",        config.Paths.ProjectFieldsDriftOutput);
        var outMd      = CommandHelper.Resolve(args, "--out-md",     config.Paths.ProjectFieldsDriftMdOutput);

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner and --repo. Provide via args or scripts/github/flowos-github.config.json.");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(project))
        {
            Console.Error.WriteLine("Missing --project. Provide the GitHub Project title.");
            return 1;
        }

        var operation = provider.GetRequiredService<DetectProjectFieldDriftOperation>();
        var command = new DetectProjectFieldDriftCommand(
            new GitHubRepositoryRef(owner, repo),
            project,
            fieldMap!);

        var result = await operation.ExecuteAsync(command, CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Project field detection failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;

        foreach (var w in report.Warnings)
            Console.WriteLine($"[WARN] {w}");

        Console.WriteLine($"Project field drift: {report.MissingCount} missing, {report.MismatchCount} mismatch, {report.UnsupportedCount} unsupported.");

        if (outJson is not null)
        {
            EnsureDirectory(outJson);
            await File.WriteAllTextAsync(outJson, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"JSON report: {outJson}");
        }

        if (outMd is not null)
        {
            EnsureDirectory(outMd);
            await File.WriteAllTextAsync(outMd, RenderDetectMarkdown(report)).ConfigureAwait(false);
            Console.WriteLine($"Markdown report: {outMd}");
        }

        return 0;
    }

    private static string RenderDetectMarkdown(ProjectFieldDriftReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Project Field Drift Report");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt}");
        sb.AppendLine($"**Repository:** {report.Owner}/{report.Repository}");
        sb.AppendLine($"**Project:** {report.ProjectTitle}");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Finding Type | Count |");
        sb.AppendLine("|--------------|-------|");
        sb.AppendLine($"| Missing | {report.MissingCount} |");
        sb.AppendLine($"| Mismatch | {report.MismatchCount} |");
        sb.AppendLine($"| Unsupported | {report.UnsupportedCount} |");
        sb.AppendLine();

        if (report.Warnings.Count > 0)
        {
            sb.AppendLine("## Warnings");
            sb.AppendLine();
            foreach (var w in report.Warnings)
                sb.AppendLine($"- {w}");
            sb.AppendLine();
        }

        foreach (var findingType in Enum.GetValues<ProjectFieldFindingType>())
        {
            var group = report.Findings.Where(f => f.FindingType == findingType).ToArray();
            if (group.Length == 0) continue;

            sb.AppendLine($"## {findingType}");
            sb.AppendLine();
            foreach (var f in group)
            {
                sb.AppendLine($"- **#{f.IssueNumber}** `{f.FieldName}`: {f.Message}");
                if (f.ExpectedValue is not null)
                    sb.AppendLine($"  - Expected: `{f.ExpectedValue}`");
                if (f.ActualValue is not null)
                    sb.AppendLine($"  - Actual: `{f.ActualValue}`");
            }
            sb.AppendLine();
        }

        sb.AppendLine("## Command Evidence");
        sb.AppendLine();
        sb.AppendLine("```");
        sb.AppendLine($"flowos-github project fields detect --owner {report.Owner} --repo {report.Repository} --project \"{report.ProjectTitle}\"");
        sb.AppendLine($"Generated: {report.GeneratedAt}");
        sb.AppendLine($"Findings: {report.Findings.Count} ({report.MissingCount} missing, {report.MismatchCount} mismatch, {report.UnsupportedCount} unsupported)");
        sb.AppendLine("```");

        return sb.ToString();
    }

    // ---- plan ----

    private static async Task<int> RunPlan(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var driftPath = CommandHelper.Resolve(args, "--drift", config.Paths.ProjectFieldsDriftOutput);
        var outPath   = CommandHelper.Resolve(args, "--out",   config.Paths.ProjectFieldsPlanOutput);

        if (driftPath is null)
        {
            Console.Error.WriteLine("Missing --drift path. Run 'project fields detect' first.");
            return 1;
        }

        if (!File.Exists(driftPath))
        {
            Console.Error.WriteLine($"Drift report not found: {driftPath}");
            return 1;
        }

        ProjectFieldDriftReport driftReport;
        try
        {
            var json = await File.ReadAllTextAsync(driftPath).ConfigureAwait(false);
            driftReport = JsonSerializer.Deserialize<ProjectFieldDriftReport>(
                json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException("Drift report deserialized as null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read drift report: {ex.Message}");
            return 1;
        }

        var operation = provider.GetRequiredService<PlanProjectFieldDriftOperation>();
        var result = await operation.ExecuteAsync(
            new PlanProjectFieldDriftCommand(driftReport), CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Plan generation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var plan = result.Value!;

        Console.WriteLine($"Project field plan: {plan.SafeToApplyCount} safe, {plan.RequiresConfirmationCount} confirm, {plan.ManualOnlyCount} manual.");

        if (outPath is not null)
        {
            EnsureDirectory(outPath);
            await File.WriteAllTextAsync(outPath, RenderPlanMarkdown(plan)).ConfigureAwait(false);
            Console.WriteLine($"Plan written to: {outPath}");
        }

        return 0;
    }

    private static string RenderPlanMarkdown(ProjectFieldDriftPlan plan)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Project Field Drift Plan");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {plan.GeneratedAt}");
        sb.AppendLine($"**Project:** {plan.ProjectTitle}");
        sb.AppendLine();
        sb.AppendLine("## Classification Summary");
        sb.AppendLine();
        sb.AppendLine("| Classification | Count |");
        sb.AppendLine("|----------------|-------|");
        sb.AppendLine($"| SafeToApply | {plan.SafeToApplyCount} |");
        sb.AppendLine($"| RequiresConfirmation | {plan.RequiresConfirmationCount} |");
        sb.AppendLine($"| ManualOnly | {plan.ManualOnlyCount} |");
        sb.AppendLine();

        foreach (var classification in Enum.GetValues<ProjectFieldActionClassification>())
        {
            var group = plan.Actions.Where(a => a.Classification == classification).ToArray();
            if (group.Length == 0) continue;

            sb.AppendLine($"## {classification}");
            sb.AppendLine();
            foreach (var action in group)
            {
                sb.AppendLine($"- **#{action.IssueNumber}** `{action.FieldName}`: {action.Description}");
                if (action.ClassificationReason is not null)
                    sb.AppendLine($"  - Reason: {action.ClassificationReason}");
                if (action.ExpectedValue is not null)
                    sb.AppendLine($"  - Would set: `{action.ExpectedValue}`");
            }
            sb.AppendLine();
        }

        sb.AppendLine("> **Note:** This plan is read-only. No Project field mutations have been performed.");
        sb.AppendLine("> Phase 1 only. Apply support requires Phase 2 (`project fields apply --confirm`).");

        return sb.ToString();
    }

    // ---- shared ----

    private static int PrintHelp()
    {
        Console.WriteLine("Usage: flowos-github project fields <detect|plan> [options]");
        Console.WriteLine("  detect  Read current Project field values and compare against issue metadata.");
        Console.WriteLine("          Options: --owner --repo --project --field-map --out --out-md");
        Console.WriteLine("  plan    Classify drift findings from a detect report.");
        Console.WriteLine("          Options: --drift <json-path> --out <md-path>");
        return 1;
    }

    private static void EnsureDirectory(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
    }
}
