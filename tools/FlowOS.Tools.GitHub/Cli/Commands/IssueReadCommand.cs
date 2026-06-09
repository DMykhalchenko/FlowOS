using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IssueReadCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo))
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter (and no config default).");
            return 1;
        }

        if (!CommandHelper.TryGetInt(args, "--issue", out var issueNumber))
        {
            Console.Error.WriteLine("Missing --issue parameter.");
            return 1;
        }

        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var result = await issueService.GetIssueAsync(new GitHubRepositoryRef(owner, repo), issueNumber, CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            var msg = string.Join("; ", result.Errors);
            if (msg.Contains("not found", StringComparison.OrdinalIgnoreCase) || msg.Contains("Could not resolve", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"Issue #{issueNumber} not found.");
                return 2;
            }
            Console.Error.WriteLine($"issue read failed: {msg}");
            return 1;
        }

        var issue = result.Value!;
        var url = $"https://github.com/{owner}/{repo}/issues/{issue.Number}";
        var output = new
        {
            number = issue.Number,
            title = issue.Title,
            state = issue.State.ToLowerInvariant(),
            labels = issue.Labels.Select(l => l.Name).ToArray(),
            milestone = issue.Milestone?.Title,
            body = issue.Body,
            url
        };

        Console.WriteLine(JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
}
