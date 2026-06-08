using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class PullRequestValidateCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--pr", out var prNumber))
        {
            Console.Error.WriteLine("Missing --pr parameter.");
            return 1;
        }

        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var outputPath = CommandHelper.GetOption(args, "--out");
        var reportWriter = new CommandReportWriter("pr validate", CommandHelper.GetOption(args, "--report-out"));

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var operation = provider.GetRequiredService<ValidatePullRequestBodyOperation>();
        var result = await operation.ExecuteAsync(
            new ValidatePullRequestBodyCommand(new GitHubRepositoryRef(owner, repo), prNumber),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("PR validation failed: " + string.Join(';', result.Errors));
            foreach (var e in result.Errors)
                reportWriter.AddError(e);
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var report = result.Value!;
        var summary = report.Pipeline.ToMarkdownSummary($"PR #{prNumber}");

        Console.WriteLine(summary);

        if (outputPath is not null)
        {
            await File.WriteAllTextAsync(outputPath, summary).ConfigureAwait(false);
            reportWriter.AddArtifact(outputPath);
        }

        // Emit GitHub Actions job summary if available.
        var summaryFile = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
        if (summaryFile is not null)
            await File.AppendAllTextAsync(summaryFile, summary).ConfigureAwait(false);

        reportWriter.SetProcessed(1);
        var exitCode = report.Pipeline.ExitCode;
        await reportWriter.WriteAsync(exitCode).ConfigureAwait(false);
        return exitCode;
    }
}
