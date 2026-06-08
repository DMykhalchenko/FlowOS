using System.Text.Json;
using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class StateExportCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var outPath = CommandHelper.Resolve(args, "--out", config.Paths.StateOutput);
        var project = CommandHelper.Resolve(args, "--project", config.Project.Title);

        var reportWriter = new CommandReportWriter("state export", CommandHelper.GetOption(args, "--report-out"));

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner and --repo. Provide via args or scripts/github/flowos-github.config.json.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        outPath ??= ".tmp/flowos/state/github-state.json";

        var operation = provider.GetRequiredService<ExportGitHubStateOperation>();
        var command = new ExportGitHubStateCommand(new GitHubRepositoryRef(owner, repo), project, outPath);
        var result = await operation.ExecuteAsync(command, CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("State export failed: " + string.Join("; ", result.Errors));
            foreach (var e in result.Errors)
                reportWriter.AddError(e);
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var snapshot = result.Value!;

        foreach (var warning in snapshot.Warnings)
        {
            Console.WriteLine($"[WARN] {warning}");
            reportWriter.AddWarning(warning);
        }

        var outputDir = Path.GetDirectoryName(outPath);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        var json = JsonSerializer.Serialize(snapshot, JsonOptions);
        await File.WriteAllTextAsync(outPath, json).ConfigureAwait(false);

        Console.WriteLine($"GitHub state exported to: {outPath}");
        Console.WriteLine($"  Issues: {snapshot.Issues.Count}");
        Console.WriteLine($"  Labels: {snapshot.Labels.Count}");
        Console.WriteLine($"  Milestones: {snapshot.Milestones.Count}");
        Console.WriteLine($"  Project items: {snapshot.ProjectItems.Count}");
        Console.WriteLine($"  Relations: {snapshot.Relations.Count}");
        Console.WriteLine($"  Pull requests: {snapshot.PullRequests.Count}");
        Console.WriteLine($"  Warnings: {snapshot.Warnings.Count}");

        reportWriter.SetProcessed(snapshot.Issues.Count);
        reportWriter.AddArtifact(outPath);
        await reportWriter.WriteAsync(0).ConfigureAwait(false);
        return 0;
    }
}
