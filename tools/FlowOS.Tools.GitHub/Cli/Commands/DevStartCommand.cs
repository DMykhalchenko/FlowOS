using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Creates a correctly-named branch for the issue and optionally links it.
/// Usage: flowos-github dev start --issue &lt;N&gt; [--owner &lt;o&gt;] [--repo &lt;r&gt;] [--base &lt;branch&gt;]
/// Owner and repo default to flowos-github.config.json when not supplied.
/// </summary>
internal static class DevStartCommand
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
        var baseBranch = CommandHelper.Resolve(args, "--base", null, "main");

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo. Pass them as flags or set repository.owner/name in flowos-github.config.json.");
            return 1;
        }

        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var issueResult = await issueService.GetIssueAsync(new GitHubRepositoryRef(owner, repo), issueNumber, CancellationToken.None).ConfigureAwait(false);
        if (issueResult.IsFailure)
        {
            Console.Error.WriteLine("Could not fetch issue: " + string.Join(';', issueResult.Errors));
            return 1;
        }

        var issue = issueResult.Value!;
        var branchName = BuildBranchName(issue);

        Console.WriteLine($"Branch: {branchName}");
        Console.WriteLine($"Base:   {baseBranch}");
        Console.WriteLine();

        var gitResult = RunGit($"checkout -b {branchName} {baseBranch}");
        if (gitResult != 0)
        {
            Console.Error.WriteLine($"git checkout failed (exit {gitResult}). Branch may already exist — try: git checkout {branchName}");
            return gitResult;
        }

        var commitTemplate = BuildCommitTemplate(issue);
        var templatePath = ".git/flowos-commit-template";
        await File.WriteAllTextAsync(templatePath, commitTemplate).ConfigureAwait(false);
        RunGit($"config commit.template {templatePath}");

        Console.WriteLine($"Switched to branch '{branchName}'.");
        Console.WriteLine($"Commit template set ({templatePath}). Run `git commit` to use it.");
        return 0;
    }

    internal static string BuildBranchName(GitHubIssueDetails issue)
    {
        var typeLabel = issue.LabelNames.FirstOrDefault(l => l.StartsWith("type:", StringComparison.OrdinalIgnoreCase));
        var prefix = typeLabel switch
        {
            var l when l?.Contains("epic", StringComparison.OrdinalIgnoreCase) == true => "epic",
            var l when l?.Contains("feature", StringComparison.OrdinalIgnoreCase) == true => "feat",
            var l when l?.Contains("bug", StringComparison.OrdinalIgnoreCase) == true => "fix",
            var l when l?.Contains("chore", StringComparison.OrdinalIgnoreCase) == true => "chore",
            _ => "task",
        };

        var slug = Slugify(StripIssueTypePrefix(issue.Title));
        return $"{prefix}/{slug}-{issue.Number}";
    }

    private static string BuildCommitTemplate(GitHubIssueDetails issue)
    {
        var traceIds = ExtractTraceIds(issue.Body);
        return $"""
# {StripIssueTypePrefix(issue.Title)} (#{issue.Number})
#
# Trace IDs: {traceIds}
# Issue: https://github.com/{issue.Repository.Owner}/{issue.Repository.Name}/issues/{issue.Number}
#
# Describe what changed and why:

""";
    }

    private static string ExtractTraceIds(string body)
    {
        var idx = body.IndexOf("Trace IDs:", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return "TRC-TBD";
        var lineEnd = body.IndexOf('\n', idx);
        var line = lineEnd < 0 ? body.Substring(idx) : body.Substring(idx, lineEnd - idx);
        return line.Substring("Trace IDs:".Length).Trim();
    }

    internal static string StripIssueTypePrefix(string title)
    {
        foreach (var prefix in new[] { "[Epic] ", "[Feature] ", "[Task] ", "[Bug] ", "[Chore] " })
        {
            if (title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return title.Substring(prefix.Length);
        }
        return title;
    }

    internal static string Slugify(string text)
    {
        var slug = System.Text.RegularExpressions.Regex.Replace(
                text.ToLowerInvariant().Trim(), @"[^a-z0-9]+", "-")
            .Trim('-');
        return slug[..Math.Min(50, slug.Length)];
    }

    private static int RunGit(string arguments)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git", arguments)
        {
            RedirectStandardOutput = false,
            RedirectStandardError = false,
            UseShellExecute = false,
        };
        using var process = System.Diagnostics.Process.Start(psi);
        process?.WaitForExit();
        return process?.ExitCode ?? 1;
    }
}
