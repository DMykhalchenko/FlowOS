using FlowOS.Tools.GitHub.Ci;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using CiTestParams = FlowOS.Tools.GitHub.Ci.CiTestParams;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class CiTestCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var prStr        = CommandHelper.Resolve(args, "--pr", null);
        var owner        = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo         = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var sourceRoot   = CommandHelper.Resolve(args, "--source", null) ?? Directory.GetCurrentDirectory();
        var coverageXml  = CommandHelper.Resolve(args, "--coverage-xml", null);
        var withCoverage = CommandHelper.HasFlag(args, "--coverage");
        var postComment  = CommandHelper.HasFlag(args, "--comment");
        var dryRun       = CommandHelper.HasFlag(args, "--dry-run");

        if (!int.TryParse(prStr, out var prNumber) || prNumber <= 0)
        {
            Console.Error.WriteLine("Missing or invalid --pr <N>.");
            return 1;
        }

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner / --repo. Provide via args or flowos-github.config.json.");
            return 1;
        }

        var operation = provider.GetRequiredService<CiTestOperation>();
        var command = new CiTestParams(
            new GitHubRepositoryRef(owner, repo),
            prNumber,
            withCoverage,
            postComment,
            dryRun,
            sourceRoot,
            coverageXml);

        var result = await operation.ExecuteAsync(command, CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("ci test failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var outcome = result.Value!;
        return outcome.Failed > 0 || outcome.ContainerExitCode != 0 ? 1 : 0;
    }
}
