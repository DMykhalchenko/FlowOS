using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IssueListCommand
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

        var filterLabels = CommandHelper.GetAll(args, "--label");
        var milestoneFilter = CommandHelper.GetOption(args, "--milestone");
        var stateFilter = CommandHelper.GetOption(args, "--state") ?? "open";
        var limit = CommandHelper.ResolveInt(args, "--limit", 100);
        var jsonOutput = CommandHelper.HasFlag(args, "--json");

        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var repository = new GitHubRepositoryRef(owner, repo);

        IReadOnlyList<GitHubIssueDetails> issues;

        if (filterLabels.Count > 0)
        {
            var combined = new List<GitHubIssueDetails>();
            foreach (var label in filterLabels)
            {
                var result = await issueService.ListOpenIssuesByLabelAsync(repository, label, CancellationToken.None).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    Console.Error.WriteLine($"issue list failed for label '{label}': {string.Join("; ", result.Errors)}");
                    return 1;
                }
                combined.AddRange(result.Value!);
            }
            // Deduplicate by number; intersection when multiple labels provided
            issues = filterLabels.Count == 1
                ? combined
                : combined.GroupBy(i => i.Number)
                          .Where(g => g.Count() == filterLabels.Count)
                          .Select(g => g.First())
                          .ToList();
        }
        else
        {
            var states = stateFilter == "all" ? new[] { "open", "closed" }
                       : stateFilter == "closed" ? new[] { "closed" }
                       : new[] { "open" };
            var numbersResult = await issueService.ListAllIssueNumbersAsync(repository, states, CancellationToken.None).ConfigureAwait(false);
            if (numbersResult.IsFailure)
            {
                Console.Error.WriteLine($"issue list failed: {string.Join("; ", numbersResult.Errors)}");
                return 1;
            }
            // ListAllIssueNumbers returns numbers only — fetch details for each (up to limit)
            var detailTasks = numbersResult.Value!
                .Take(limit)
                .Select(n => issueService.GetIssueAsync(repository, n, CancellationToken.None));
            var detailResults = await Task.WhenAll(detailTasks).ConfigureAwait(false);
            issues = detailResults.Where(r => r.IsSuccess).Select(r => r.Value!).ToList();
        }

        if (milestoneFilter is not null)
            issues = issues.Where(i => string.Equals(i.Milestone?.Title, milestoneFilter, StringComparison.OrdinalIgnoreCase)).ToList();

        issues = issues.Take(limit).ToList();

        if (jsonOutput)
        {
            var output = issues.Select(i => new
            {
                number = i.Number,
                title = i.Title,
                state = i.State.ToLowerInvariant(),
                labels = i.Labels.Select(l => l.Name).ToArray(),
                milestone = i.Milestone?.Title,
                url = $"https://github.com/{owner}/{repo}/issues/{i.Number}"
            });
            Console.WriteLine(JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            foreach (var i in issues)
                Console.WriteLine($"#{i.Number}\t[{string.Join(", ", i.Labels.Select(l => l.Name))}]\t{i.Title}");
        }

        return 0;
    }
}
