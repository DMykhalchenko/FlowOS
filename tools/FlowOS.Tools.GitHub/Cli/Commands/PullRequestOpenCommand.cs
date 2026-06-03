using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Opens a PR with body pre-populated from the linked issue context.
/// Usage: flowos-github pr open --issue &lt;N&gt; [--branch &lt;b&gt;] [--base &lt;b&gt;] [--owner &lt;o&gt;] [--repo &lt;r&gt;] [--template &lt;path&gt;]
/// </summary>
internal static class PullRequestOpenCommand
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
        var branch = CommandHelper.GetOption(args, "--branch");
        var baseBranch = CommandHelper.GetOption(args, "--base") ?? "main";
        var templatePath = CommandHelper.GetOption(args, "--template") ?? ".github/pull_request_template.md";

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            return 1;
        }

        if (branch is null)
        {
            // Try to infer from current git branch.
            branch = ReadCurrentBranch();
            if (branch is null)
            {
                Console.Error.WriteLine("Could not determine current branch. Provide --branch <name>.");
                return 1;
            }
            Console.WriteLine($"Using current branch: {branch}");
        }

        if (!File.Exists(templatePath))
        {
            Console.Error.WriteLine($"PR template not found: {templatePath}");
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
        var template = new FlowOSPullRequestTemplateDefinition { FilePath = templatePath, Content = content, Sections = sections, RequiredSections = requiredSections };

        var operation = provider.GetRequiredService<OpenPullRequestOperation>();
        var projectTitle = CommandHelper.Resolve(args, "--project", config.Project.Title);

        var result = await operation.ExecuteAsync(
            new OpenPullRequestCommand(new GitHubRepositoryRef(owner, repo), branch, baseBranch, issueNumber, template, projectTitle, config.Project.NodeId),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("PR open failed: " + string.Join(';', result.Errors));
            return 1;
        }

        var report = result.Value!;
        Console.WriteLine($"Pull request #{report.PullRequestNumber} created: {report.Url}");
        foreach (var item in report.ManualVerificationRequired)
        {
            Console.WriteLine($"Manual Verification Required: {item}");
        }
        return 0;
    }

    private static bool IsSectionOptional(string content, string sectionHeader)
    {
        var idx = content.IndexOf(sectionHeader, StringComparison.Ordinal);
        if (idx < 0) return false;
        var nextSection = content.IndexOf("\n## ", idx + 1, StringComparison.Ordinal);
        var sectionBody = nextSection < 0 ? content.Substring(idx) : content.Substring(idx, nextSection - idx);
        return sectionBody.Contains("<!-- Optional", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadCurrentBranch()
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", "rev-parse --abbrev-ref HEAD")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            using var process = System.Diagnostics.Process.Start(psi);
            var branch = process?.StandardOutput.ReadToEnd().Trim();
            process?.WaitForExit();
            return string.IsNullOrWhiteSpace(branch) || branch == "HEAD" ? null : branch;
        }
        catch { return null; }
    }
}
