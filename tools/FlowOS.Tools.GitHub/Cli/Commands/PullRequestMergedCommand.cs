using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Called after a PR is merged. Sets Status = Done on the PR and its closing issues.
/// Usage: flowos-github pr merged --pr &lt;N&gt; [--owner &lt;o&gt;] [--repo &lt;r&gt;]
/// </summary>
internal static class PullRequestMergedCommand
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

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo. Pass them as flags or set repository.owner/name in flowos-github.config.json.");
            return 1;
        }

        var operation = provider.GetRequiredService<PrMergedOperation>();
        var command = new PrMergedCommand(new GitHubRepositoryRef(owner, repo), prNumber);
        var result = await operation.ExecuteAsync(command, CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine(string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;
        foreach (var msg in report.Updated)
            Console.WriteLine($"Status set to 'Done' for {msg}.");
        foreach (var msg in report.Skipped)
            Console.WriteLine(msg);
        foreach (var msg in report.Failed)
            Console.Error.WriteLine($"Failed: {msg}. Set it manually.");

        return report.Failed.Count > 0 ? 1 : 0;
    }
}
