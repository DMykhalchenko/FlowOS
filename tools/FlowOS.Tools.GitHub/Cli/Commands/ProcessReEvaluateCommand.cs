using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class ProcessReEvaluateCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo  = CommandHelper.Resolve(args, "--repo",  config.Repository.Name);
        var apply   = CommandHelper.HasFlag(args, "--apply");
        var confirm = CommandHelper.HasFlag(args, "--confirm");
        var dryRun  = CommandHelper.HasFlag(args, "--dry-run") || (apply && !confirm);

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo. Provide via args or scripts/github/flowos-github.config.json.");
            return 1;
        }

        var mode = apply && confirm ? "apply" : "report-only";
        Console.WriteLine($"Process re-evaluate [{mode}]: {owner}/{repo}");

        var operation = provider.GetRequiredService<ProcessReEvaluateOperation>();
        var result = await operation.ExecuteAsync(
            new ProcessReEvaluateParams(new GitHubRepositoryRef(owner, repo), apply && confirm, dryRun),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Process re-evaluate failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;
        Console.WriteLine($"Evaluated: {report.TotalEvaluated} issues with status:needs-info");
        Console.WriteLine($"False positives (label is stale): {report.FalsePositives.Count}");
        Console.WriteLine($"Genuine gaps (still missing fields): {report.GenuineGaps.Count}");

        if (report.FalsePositives.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("False positives — label can be removed:");
            foreach (var (num, title) in report.FalsePositives)
                Console.WriteLine($"  #{num}: {title}");
        }

        if (report.GenuineGaps.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Genuine gaps — still missing required fields:");
            foreach (var (num, title, violations) in report.GenuineGaps)
            {
                Console.WriteLine($"  #{num}: {title}");
                foreach (var v in violations)
                    Console.WriteLine($"    - {v.Code}: {v.Message}");
            }
        }

        if (apply && confirm)
        {
            Console.WriteLine();
            Console.WriteLine($"Labels removed: {report.LabelRemovedCount}");
        }
        else if (apply && !confirm)
        {
            Console.WriteLine();
            Console.WriteLine("Dry run: no labels removed. Add --confirm to apply.");
        }
        else
        {
            Console.WriteLine();
            Console.WriteLine("Report-only run. To remove stale labels: process re-evaluate --apply --confirm");
        }

        return 0;
    }
}
