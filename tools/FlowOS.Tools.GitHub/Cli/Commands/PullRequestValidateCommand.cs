using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class PullRequestValidateCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--pr", out var prNumber))
        {
            Console.Error.WriteLine("Missing --pr parameter.");
            return 1;
        }

        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var templatePath = CommandHelper.GetOption(args, "--template") ?? ".github/pull_request_template.md";
        var outputPath = CommandHelper.GetOption(args, "--out");

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            return 1;
        }

        // Load template sections from the PR template file.
        FlowOSPullRequestTemplateDefinition template;
        if (!File.Exists(templatePath))
        {
            Console.Error.WriteLine($"PR template not found at: {templatePath}");
            return 1;
        }

        var content = await File.ReadAllTextAsync(templatePath).ConfigureAwait(false);
        var sections = content.Split('\n')
            .Where(l => l.TrimStart().StartsWith("## ", StringComparison.Ordinal))
            .Select(l => l.TrimStart().Substring(3).Trim())
            .ToArray();
        var requiredSections = sections
            .Where(s => !IsSectionOptional(content, $"## {s}"))
            .ToArray();

        template = new FlowOSPullRequestTemplateDefinition
        {
            FilePath = templatePath,
            Content = content,
            Sections = sections,
            RequiredSections = requiredSections,
        };

        var operation = new ValidatePullRequestBodyOperation(provider.GetRequiredService<IGitHubPullRequestService>());
        var result = await operation.ExecuteAsync(
            new ValidatePullRequestBodyCommand(new GitHubRepositoryRef(owner, repo), prNumber, template),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("PR validation failed: " + string.Join(';', result.Errors));
            return 1;
        }

        var report = result.Value!;
        var summary = report.Pipeline.ToMarkdownSummary($"PR #{prNumber}");

        Console.WriteLine(summary);

        if (outputPath is not null)
            await File.WriteAllTextAsync(outputPath, summary).ConfigureAwait(false);

        // Emit GitHub Actions job summary if available.
        var summaryFile = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
        if (summaryFile is not null)
            await File.AppendAllTextAsync(summaryFile, summary).ConfigureAwait(false);

        return report.Pipeline.ExitCode;
    }

    private static bool IsSectionOptional(string content, string sectionHeader)
    {
        var idx = content.IndexOf(sectionHeader, StringComparison.Ordinal);
        if (idx < 0) return false;
        var nextSection = content.IndexOf("\n## ", idx + 1, StringComparison.Ordinal);
        var sectionBody = nextSection < 0 ? content.Substring(idx) : content.Substring(idx, nextSection - idx);
        return sectionBody.Contains("<!-- Optional", StringComparison.OrdinalIgnoreCase);
    }
}
