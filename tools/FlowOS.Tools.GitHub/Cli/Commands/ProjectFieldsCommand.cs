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
            "apply"  => await RunApply(provider, args),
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

        var driftPath   = CommandHelper.Resolve(args, "--drift",    config.Paths.ProjectFieldsDriftOutput);
        var outPath     = CommandHelper.Resolve(args, "--out",      config.Paths.ProjectFieldsPlanOutput);
        var outJsonPath = CommandHelper.Resolve(args, "--out-json", config.Paths.ProjectFieldsPlanJsonOutput);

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

        if (outJsonPath is not null)
        {
            EnsureDirectory(outJsonPath);
            await File.WriteAllTextAsync(outJsonPath, JsonSerializer.Serialize(plan, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Plan JSON written to: {outJsonPath}");
        }

        return 0;
    }

    // ---- apply ----

    private static async Task<int> RunApply(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var planPath    = CommandHelper.Resolve(args, "--plan",     config.Paths.ProjectFieldsPlanJsonOutput);
        var confirm     = args.Contains("--confirm", StringComparer.OrdinalIgnoreCase);
        var outPath     = CommandHelper.Resolve(args, "--out",      config.Paths.ProjectFieldsApplyMdOutput);
        var outJsonPath = CommandHelper.Resolve(args, "--out-json", config.Paths.ProjectFieldsApplyJsonOutput);

        if (planPath is null || !File.Exists(planPath))
        {
            Console.Error.WriteLine($"Plan JSON not found: {planPath ?? "(not specified)"}. Run 'project fields plan' first.");
            return 1;
        }

        ProjectFieldDriftPlan plan;
        try
        {
            var json = await File.ReadAllTextAsync(planPath).ConfigureAwait(false);
            plan = JsonSerializer.Deserialize<ProjectFieldDriftPlan>(
                json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException("Plan deserialized as null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read plan: {ex.Message}");
            return 1;
        }

        if (!confirm)
            Console.WriteLine("[DRY RUN] Pass --confirm to apply changes. No mutations will be performed.");

        var operation = provider.GetRequiredService<ApplyProjectFieldDriftOperation>();
        var result = await operation.ExecuteAsync(
            new ApplyProjectFieldDriftCommand(plan, confirm), CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Apply failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var summary = result.Value!;

        // Print unresolvable (schema gaps) — these are expected pre-flight failures
        foreach (var r in summary.Results.Where(r => r.Status == "Unresolvable"))
            Console.Error.WriteLine($"  [UNRESOLVABLE] #{r.IssueNumber} {r.FieldName}={r.Value}: {r.Reason}");

        // Print runtime failures (unexpected)
        foreach (var r in summary.Results.Where(r => r.Status == "Failed"))
            Console.Error.WriteLine($"  [FAILED] #{r.IssueNumber} {r.FieldName}={r.Value}: {r.Reason}");

        if (!confirm)
        {
            var wouldApply       = summary.Results.Count(r => r.Status == "DryRun");
            var wouldSkip        = summary.Results.Count(r => r.Status == "Skipped");
            var wouldUnresolvable = summary.Unresolvable;
            Console.WriteLine($"Dry run: {wouldApply} would apply, {wouldSkip} skipped by policy, {wouldUnresolvable} unresolvable.");
        }
        else
        {
            Console.WriteLine($"Apply complete: {summary.Applied} applied, {summary.Skipped} skipped, {summary.Unresolvable} unresolvable, {summary.Failed} failed.");
        }

        if (outPath is not null)
        {
            EnsureDirectory(outPath);
            await File.WriteAllTextAsync(outPath, RenderApplyMarkdown(summary)).ConfigureAwait(false);
            Console.WriteLine($"Apply summary written to: {outPath}");
        }

        if (outJsonPath is not null)
        {
            EnsureDirectory(outJsonPath);
            await File.WriteAllTextAsync(outJsonPath, JsonSerializer.Serialize(summary, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Apply JSON written to: {outJsonPath}");
        }

        // Exit non-zero only for runtime failures, not for expected unresolvable/skipped
        return summary.Failed > 0 ? 1 : 0;
    }

    private static string RenderApplyMarkdown(ProjectFieldApplySummary summary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Project Field Apply Summary");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {summary.GeneratedAt}");
        sb.AppendLine($"**Mode:** {(summary.DryRun ? "Dry Run (no mutations)" : "Confirmed Apply")}");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Status | Count | Notes |");
        sb.AppendLine("|--------|-------|-------|");
        sb.AppendLine($"| Applied | {summary.Applied} | Project field value set |");
        sb.AppendLine($"| Skipped | {summary.Skipped} | ManualOnly / deferred policy / dry-run |");
        sb.AppendLine($"| Unresolvable | {summary.Unresolvable} | Project schema gap — option not in field |");
        sb.AppendLine($"| Failed | {summary.Failed} | Runtime/mutation error |");
        sb.AppendLine();

        // Schema gap diagnostic — surface prominently when unresolvable actions exist
        var unresolvable = summary.Results.Where(r => r.Status == "Unresolvable").ToArray();
        if (unresolvable.Length > 0)
        {
            sb.AppendLine("## ⚠ Schema Gap — Action Required");
            sb.AppendLine();
            sb.AppendLine("The following actions cannot be applied because the expected option does not exist in the GitHub Project field.");
            sb.AppendLine("Add the missing options in **GitHub Project settings → Fields → [field name] → Options** and re-run apply.");
            sb.AppendLine();
            sb.AppendLine("Reference: `scripts/github/project-fields.flowos.json` defines the canonical allowed values.");
            sb.AppendLine();

            foreach (var g in unresolvable.GroupBy(r => r.FieldName).OrderBy(g => g.Key))
            {
                var missingOptions = g.Select(r => r.Value).Distinct().OrderBy(v => v).ToArray();
                sb.AppendLine($"**{g.Key}** — missing option(s): `{string.Join("`, `", missingOptions)}`");
                sb.AppendLine();
                sb.AppendLine("| Issue | Expected value | Reason |");
                sb.AppendLine("|-------|---------------|--------|");
                foreach (var r in g.OrderBy(r => r.IssueNumber))
                    sb.AppendLine($"| #{r.IssueNumber} | `{r.Value}` | {r.Reason} |");
                sb.AppendLine();
            }
        }

        // Group remaining statuses
        var statusOrder = new[] { "Applied", "Failed", "DryRun", "Skipped" };
        foreach (var status in statusOrder)
        {
            var group = summary.Results.Where(r => r.Status == status).ToArray();
            if (group.Length == 0) continue;

            sb.AppendLine($"## {status}");
            sb.AppendLine();
            foreach (var r in group.OrderBy(x => x.IssueNumber).ThenBy(x => x.FieldName))
            {
                sb.AppendLine($"- **#{r.IssueNumber}** `{r.FieldName}`: `{r.Value}`");
                if (r.Reason is not null)
                    sb.AppendLine($"  - {r.Reason}");
            }
            sb.AppendLine();
        }

        if (summary.DryRun)
        {
            sb.AppendLine("> **Note:** Dry run — no mutations were performed.");
            if (summary.Unresolvable > 0)
                sb.AppendLine("> Resolve schema gaps above, then re-run dry-run until Unresolvable = 0, then run with `--confirm`.");
            else
                sb.AppendLine("> Re-run with `--confirm` to apply.");
        }
        else
        {
            sb.AppendLine("> Re-run `project fields detect` and `project fields plan` to verify no remaining drift on applied fields.");
        }

        return sb.ToString();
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
        Console.WriteLine("Usage: flowos-github project fields <detect|plan|apply> [options]");
        Console.WriteLine("  detect  Read current Project field values and compare against issue metadata.");
        Console.WriteLine("          Options: --owner --repo --project --field-map --out --out-md");
        Console.WriteLine("  plan    Classify drift findings from a detect report.");
        Console.WriteLine("          Options: --drift <json-path> --out <md-path> --out-json <json-path>");
        Console.WriteLine("  apply   Apply SafeToApply Phase 2A actions from a plan (dry-run by default).");
        Console.WriteLine("          Options: --plan <json-path> --confirm --out <md-path> --out-json <json-path>");
        return 1;
    }

    private static void EnsureDirectory(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
    }
}
