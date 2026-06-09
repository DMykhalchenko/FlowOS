using FlowOS.Tools.GitHub.Abstraction;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class PullRequestEvidenceCommand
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
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo) || outputPath is null)
        {
            Console.Error.WriteLine("Missing --owner/--repo (or config defaults) or --out parameter.");
            return 1;
        }

        var operation = new GeneratePullRequestEvidenceOperation(provider.GetRequiredService<IGitHubPullRequestService>());
        var result = await operation.ExecuteAsync(new GeneratePullRequestEvidenceCommand(new GitHubRepositoryRef(owner, repo), prNumber), CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("PR evidence generation failed: " + string.Join(';', result.Errors));
            return 1;
        }

        var evidence = result.Value!;
        await File.WriteAllTextAsync(outputPath, evidence.Markdown, CancellationToken.None).ConfigureAwait(false);
        Console.WriteLine($"Wrote PR evidence to {outputPath}");
        return evidence.ValidationResult.IsClean ? 0 : 2;
    }
}
