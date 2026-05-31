using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class LabelSyncCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var owner = CommandHelper.GetOption(args, "--owner");
        var repo = CommandHelper.GetOption(args, "--repo");
        var taxonomyPath = CommandHelper.GetOption(args, "--taxonomy");
        if (owner is null || repo is null || taxonomyPath is null)
        {
            Console.Error.WriteLine("Missing --owner, --repo or --taxonomy parameter.");
            return 1;
        }

        if (!File.Exists(taxonomyPath))
        {
            Console.Error.WriteLine($"Taxonomy not found: {taxonomyPath}");
            return 1;
        }

        var taxonomy = await LabelTaxonomy.LoadAsync(taxonomyPath, CancellationToken.None).ConfigureAwait(false);
        var labels = taxonomy.Categories.SelectMany(kvp => kvp.Value).ToArray();
        var labelService = provider.GetRequiredService<IGitHubLabelService>();
        var result = await labelService.EnsureLabelsExistAsync(new GitHubRepositoryRef(owner, repo), labels, CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Label sync failed: " + string.Join(';', result.Errors));
            return 1;
        }

        Console.WriteLine($"Synchronized {labels.Length} labels.");
        return 0;
    }
}
