using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IssueExportCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--issue", out var issueNumber))
        {
            Console.Error.WriteLine("Missing --issue parameter.");
            return 1;
        }

        var owner = CommandHelper.GetOption(args, "--owner");
        var repo = CommandHelper.GetOption(args, "--repo");
        var outputPath = CommandHelper.GetOption(args, "--out");
        if (owner is null || repo is null || outputPath is null)
        {
            Console.Error.WriteLine("Missing --owner, --repo or --out parameter.");
            return 1;
        }

        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var issueResult = await issueService.GetIssueAsync(new GitHubRepositoryRef(owner, repo), issueNumber, CancellationToken.None).ConfigureAwait(false);
        if (issueResult.IsFailure)
        {
            Console.Error.WriteLine("Issue export failed: " + string.Join(';', issueResult.Errors));
            return 1;
        }

        var text = JsonSerializer.Serialize(issueResult.Value, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(outputPath, text, CancellationToken.None).ConfigureAwait(false);
        Console.WriteLine($"Exported issue #{issueNumber} to {outputPath}");
        return 0;
    }
}
