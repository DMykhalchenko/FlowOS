using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class RelationEnsureCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--parent", out var parent))
        {
            Console.Error.WriteLine("Missing --parent parameter.");
            return 1;
        }

        if (!CommandHelper.TryGetInt(args, "--child", out var child))
        {
            Console.Error.WriteLine("Missing --child parameter.");
            return 1;
        }

        var owner = CommandHelper.GetOption(args, "--owner");
        var repo = CommandHelper.GetOption(args, "--repo");
        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            return 1;
        }

        var modeText = CommandHelper.GetOption(args, "--relation-mode") ?? "BodyMirrorOnly";
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        if (!Enum.TryParse<GitHubRelationMode>(modeText, ignoreCase: true, out var mode))
        {
            Console.Error.WriteLine($"Unknown relation mode '{modeText}'.");
            return 1;
        }

        var operation = new EnsureParentRelationOperation(provider.GetRequiredService<IGitHubRelationService>());
        var result = await operation.ExecuteAsync(new EnsureParentRelationCommand(new GitHubRepositoryRef(owner, repo), parent, child, mode, dryRun), CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Relation ensure failed: " + string.Join(';', result.Errors));
            return 1;
        }

        var patch = result.Value!;
        Console.WriteLine(patch.PatchDescription ?? "Relation is already present.");
        return patch.IsSuccess ? 0 : 1;
    }
}
