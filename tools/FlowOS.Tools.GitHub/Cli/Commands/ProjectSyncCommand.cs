using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class ProjectSyncCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var projectTitle = CommandHelper.Resolve(args, "--project", config.Project.Title);
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo) || string.IsNullOrWhiteSpace(projectTitle))
        {
            Console.Error.WriteLine("Missing --owner, --repo or --project. Provide via args or scripts/github/flowos-github.config.json.");
            return 1;
        }

        var mode = CommandHelper.HasFlag(args, "--dry-run") ? "Dry run" : "Sync";
        var projectService = provider.GetRequiredService<IGitHubProjectService>();
        var projectResult = await projectService.ResolveProjectAsync(owner, projectTitle, CancellationToken.None).ConfigureAwait(false);
        if (projectResult.IsFailure)
        {
            Console.Error.WriteLine("Project sync failed: " + string.Join(';', projectResult.Errors));
            return 1;
        }

        Console.WriteLine($"{mode}: resolved project '{projectTitle}'.");
        return 0;
    }
}
