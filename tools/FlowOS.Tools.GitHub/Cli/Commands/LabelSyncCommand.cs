using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class LabelSyncCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var taxonomyPath = CommandHelper.GetOption(args, "--taxonomy");
        var dryRun = Array.Exists(args, a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo) || taxonomyPath is null)
        {
            Console.Error.WriteLine("Missing --owner/--repo (or config defaults) or --taxonomy parameter.");
            return 1;
        }

        if (!File.Exists(taxonomyPath))
        {
            Console.Error.WriteLine($"Taxonomy not found: {taxonomyPath}");
            return 1;
        }

        var taxonomy = await LabelTaxonomy.LoadAsync(taxonomyPath, CancellationToken.None).ConfigureAwait(false);
        var desiredLabels = taxonomy.Categories.SelectMany(kvp => kvp.Value).ToArray();

        var labelService = provider.GetRequiredService<IGitHubLabelService>();
        var restClient = provider.GetRequiredService<IGitHubRestClient>();
        var repository = new GitHubRepositoryRef(owner, repo);

        var existingResult = await labelService.ListLabelsAsync(repository, CancellationToken.None).ConfigureAwait(false);
        if (existingResult.IsFailure)
        {
            Console.Error.WriteLine("Could not fetch existing labels: " + string.Join("; ", existingResult.Errors));
            return 1;
        }

        var existingMap = existingResult.Value!.ToDictionary(l => l.Name, StringComparer.OrdinalIgnoreCase);

        var creates = new List<GitHubLabelInfo>();
        var colorUpdates = new List<(GitHubLabelInfo Desired, string CurrentColor)>();
        var descUpdates = new List<(GitHubLabelInfo Desired, string? CurrentDesc)>();

        foreach (var desired in desiredLabels)
        {
            if (!existingMap.TryGetValue(desired.Name, out var existing))
            {
                creates.Add(desired);
                continue;
            }

            var colorDiffers = !string.Equals(
                existing.Color.TrimStart('#'),
                desired.Color.TrimStart('#'),
                StringComparison.OrdinalIgnoreCase);

            var descDiffers = !string.Equals(
                existing.Description ?? string.Empty,
                desired.Description ?? string.Empty,
                StringComparison.OrdinalIgnoreCase);

            if (colorDiffers) colorUpdates.Add((desired, existing.Color));
            if (descDiffers) descUpdates.Add((desired, existing.Description));
        }

        if (dryRun)
        {
            PrintDryRunReport(creates, colorUpdates, descUpdates);
            return 0;
        }

        var errors = 0;
        foreach (var label in creates)
        {
            var result = await restClient.EnsureLabelMetadataAsync(repository, label, CancellationToken.None).ConfigureAwait(false);
            if (result.IsFailure)
            {
                Console.Error.WriteLine($"[FAIL] Create {label.Name}: {string.Join("; ", result.Errors)}");
                errors++;
            }
            else
            {
                Console.WriteLine($"[CREATE] {label.Name}");
            }
        }

        // Collect all labels that need color or description updates (deduplicated by name)
        var toUpdate = colorUpdates.Select(u => u.Desired.Name)
            .Concat(descUpdates.Select(u => u.Desired.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => desiredLabels.First(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        foreach (var label in toUpdate)
        {
            var result = await restClient.EnsureLabelMetadataAsync(repository, label, CancellationToken.None).ConfigureAwait(false);
            if (result.IsFailure)
            {
                Console.Error.WriteLine($"[FAIL] Update {label.Name}: {string.Join("; ", result.Errors)}");
                errors++;
            }
            else
            {
                Console.WriteLine($"[UPDATE] {label.Name}");
            }
        }

        var totalChanges = creates.Count + toUpdate.Length;
        Console.WriteLine($"Label sync complete: {creates.Count} created, {toUpdate.Length} updated, {errors} errors.");
        return errors > 0 ? 1 : 0;
    }

    private static void PrintDryRunReport(
        List<GitHubLabelInfo> creates,
        List<(GitHubLabelInfo Desired, string CurrentColor)> colorUpdates,
        List<(GitHubLabelInfo Desired, string? CurrentDesc)> descUpdates)
    {
        Console.WriteLine("Label sync dry-run — no changes applied.");
        Console.WriteLine();

        if (creates.Count == 0 && colorUpdates.Count == 0 && descUpdates.Count == 0)
        {
            Console.WriteLine("All labels match the taxonomy. Nothing to do.");
            return;
        }

        if (creates.Count > 0)
        {
            Console.WriteLine($"Would create {creates.Count} missing label(s):");
            foreach (var l in creates)
            {
                Console.WriteLine($"  [CREATE] {l.Name}  color={l.Color}  desc={l.Description ?? "(none)"}");
            }
            Console.WriteLine();
        }

        if (colorUpdates.Count > 0)
        {
            Console.WriteLine($"Would update color for {colorUpdates.Count} label(s):");
            foreach (var (desired, currentColor) in colorUpdates)
            {
                Console.WriteLine($"  [COLOR]  {desired.Name}  {currentColor} → {desired.Color}");
            }
            Console.WriteLine();
        }

        if (descUpdates.Count > 0)
        {
            Console.WriteLine($"Would update description for {descUpdates.Count} label(s):");
            foreach (var (desired, currentDesc) in descUpdates)
            {
                var from = string.IsNullOrEmpty(currentDesc) ? "(empty)" : currentDesc;
                var to = string.IsNullOrEmpty(desired.Description) ? "(empty)" : desired.Description;
                Console.WriteLine($"  [DESC]   {desired.Name}  \"{from}\" → \"{to}\"");
            }
            Console.WriteLine();
        }

        var totalChanges = creates.Count
            + colorUpdates.Select(u => u.Desired.Name).Concat(descUpdates.Select(u => u.Desired.Name))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count();

        Console.WriteLine($"Dry-run summary: {creates.Count} create(s), {totalChanges - creates.Count} update(s). Run without --dry-run to apply.");
    }
}
