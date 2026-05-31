using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class ProjectSyncCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var owner = CommandHelper.GetOption(args, "--owner");
        var repo = CommandHelper.GetOption(args, "--repo");
        var projectTitle = CommandHelper.GetOption(args, "--project");
        if (owner is null || repo is null || projectTitle is null)
        {
            Console.Error.WriteLine("Missing --owner, --repo or --project parameter.");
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
