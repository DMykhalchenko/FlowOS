using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IssueAuditCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--issue", out var issueNumber))
        {
            Console.Error.WriteLine("Missing --issue parameter.");
            return 1;
        }

        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            return 1;
        }

        var operation = new AuditIssueReadinessOperation(provider.GetRequiredService<IGitHubIssueService>(), provider.GetRequiredService<IGitHubProcessGuardService>());
        var result = await operation.ExecuteAsync(new AuditIssueReadinessCommand(new GitHubRepositoryRef(owner, repo), issueNumber), CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Issue audit failed: " + string.Join(';', result.Errors));
            return 1;
        }

        var report = result.Value!;
        Console.WriteLine($"Issue #{report.Issue.Number} audit {(report.ProcessResult.IsSuccess ? "passed" : "failed")}");
        foreach (var violation in report.ProcessResult.Violations)
        {
            Console.WriteLine($"- {violation.Code}: {violation.Message}");
        }

        return report.ProcessResult.IsSuccess ? 0 : 2;
    }
}
