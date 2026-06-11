using System.Text;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Notifications;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Tools.GitHub.ProjectFields;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Starts implementation work on an issue: detects dirty working trees, sets up the branch
/// idempotently, writes a local work context artifact, and sets a commit template.
/// Usage: flowos-github work start --issue &lt;N&gt; [--owner &lt;o&gt;] [--repo &lt;r&gt;] [--base &lt;branch&gt;] [--context-out &lt;path&gt;]
/// </summary>
internal static class WorkStartCommand
{
    private const string StatusFieldName = "Status";
    private const string InProgressStatus = "In Progress";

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
        var contextOut = CommandHelper.GetOption(args, "--context-out")
            ?? $".tmp/flowos/work-context/{issueNumber}.json";
        var reportWriter = new CommandReportWriter("work start", CommandHelper.GetOption(args, "--report-out"));

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo. Pass them as flags or set repository.owner/name in flowos-github.config.json.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        if (IsWorkingTreeDirty())
        {
            Console.Error.WriteLine("Working tree has uncommitted changes. Commit or stash them before starting work on a new issue.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var issueResult = await issueService.GetIssueAsync(new GitHubRepositoryRef(owner, repo), issueNumber, CancellationToken.None).ConfigureAwait(false);
        if (issueResult.IsFailure)
        {
            Console.Error.WriteLine("Could not fetch issue: " + string.Join(';', issueResult.Errors));
            foreach (var e in issueResult.Errors)
                reportWriter.AddError(e);
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var issue = issueResult.Value!;
        var branchName = DevStartCommand.BuildBranchName(issue);

        Console.WriteLine($"Branch: {branchName}");
        Console.WriteLine($"Base:   {baseBranch}");
        Console.WriteLine();

        var branchExitCode = SetupBranch(branchName, baseBranch!);
        if (branchExitCode != 0)
        {
            await reportWriter.WriteAsync(branchExitCode).ConfigureAwait(false);
            return branchExitCode;
        }

        var templatePath = ".git/flowos-commit-template";
        var commitTemplate = BuildCommitTemplate(issue);
        await File.WriteAllTextAsync(templatePath, commitTemplate).ConfigureAwait(false);
        RunGit($"config commit.template {templatePath}");

        var operation = provider.GetRequiredService<CollectIssueWorkContextOperation>();
        var contextResult = await operation.ExecuteAsync(
            new CollectIssueWorkContextCommand(new GitHubRepositoryRef(owner, repo), issueNumber, contextOut),
            CancellationToken.None).ConfigureAwait(false);

        if (contextResult.IsFailure)
        {
            Console.Error.WriteLine("Work context could not be collected: " + string.Join(';', contextResult.Errors));
            Console.Error.WriteLine("Branch and commit template are set. Proceed with manual context gathering.");
        }
        else
        {
            var report = contextResult.Value!;
            Console.WriteLine($"Work context written to: {report.ArtifactPath}");
            reportWriter.AddArtifact(report.ArtifactPath);
            foreach (var item in report.Context.ManualVerificationRequired)
                Console.WriteLine($"Manual Verification Required: {item}");
        }

        await TrySetStatusInProgressAsync(provider, issue).ConfigureAwait(false);
        await NotifyMetadataReadinessAsync(provider, issue).ConfigureAwait(false);

        reportWriter.SetProcessed(1);
        await reportWriter.WriteAsync(0).ConfigureAwait(false);
        return 0;
    }

    /// <summary>
    /// Best-effort desktop notification summarising whether the started issue has complete process
    /// metadata, and what is missing if not. Never throws — a notification failure must not fail the start.
    /// </summary>
    private static async Task NotifyMetadataReadinessAsync(IServiceProvider provider, GitHubIssueDetails issue)
    {
        try
        {
            var guard = provider.GetRequiredService<IGitHubProcessGuardService>();
            var result = await guard.ValidateIssueReadinessAsync(issue, CancellationToken.None).ConfigureAwait(false);
            var missing = result.Violations.Select(v => HumanizeViolation(v.Code)).ToList();
            DesktopNotifier.Send(NotificationMessages.IssueReadiness(issue.Number, result.IsSuccess, missing));
        }
        catch
        {
            // Notification is ambient and best-effort; never block work start on it.
        }
    }

    private static string HumanizeViolation(string code)
    {
        var name = code.StartsWith("Missing", StringComparison.Ordinal) ? code["Missing".Length..]
                 : code.StartsWith("Unknown", StringComparison.Ordinal) ? code["Unknown".Length..]
                 : code;

        var sb = new StringBuilder();
        foreach (var ch in name)
        {
            if (char.IsUpper(ch) && sb.Length > 0)
                sb.Append(' ');
            sb.Append(char.ToLowerInvariant(ch));
        }

        return sb.Length > 0 ? sb.ToString() : code;
    }

    private static async Task TrySetStatusInProgressAsync(IServiceProvider provider, GitHubIssueDetails issue)
    {
        if (!issue.ProjectItems.Any())
            return;

        var projectService = provider.GetRequiredService<IGitHubProjectService>();
        foreach (var item in issue.ProjectItems)
        {
            var result = await projectService.SetProjectFieldValueAsync(item.ItemId, StatusFieldName, InProgressStatus, CancellationToken.None).ConfigureAwait(false);
            if (result.IsSuccess)
                Console.WriteLine($"Status set to 'In Progress' in '{item.ProjectTitle}'.");
            else
                Console.WriteLine($"Could not set Status in '{item.ProjectTitle}': {string.Join("; ", result.Errors)}. Set it manually.");
        }
    }

    private static int SetupBranch(string branchName, string baseBranch)
    {
        var currentBranch = ReadCurrentBranch();
        if (currentBranch == branchName)
        {
            Console.WriteLine($"Already on branch '{branchName}'.");
            return 0;
        }

        if (BranchExists(branchName))
        {
            var switchCode = RunGit($"checkout {branchName}");
            if (switchCode != 0)
            {
                Console.Error.WriteLine($"git checkout {branchName} failed (exit {switchCode}).");
                return switchCode;
            }
            Console.WriteLine($"Switched to existing branch '{branchName}'.");
            return 0;
        }

        var createCode = RunGit($"checkout -b {branchName} {baseBranch}");
        if (createCode != 0)
        {
            Console.Error.WriteLine($"git checkout -b failed (exit {createCode}).");
            return createCode;
        }
        Console.WriteLine($"Switched to new branch '{branchName}'.");
        return 0;
    }

    private static bool IsWorkingTreeDirty()
    {
        // Untracked files (lines starting with "??") are not dirty — only staged or modified
        // tracked files block a branch switch. Untracked files carry over safely.
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", "status --porcelain")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            using var process = System.Diagnostics.Process.Start(psi);
            var output = process?.StandardOutput.ReadToEnd() ?? string.Empty;
            process?.WaitForExit();
            return output
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Any(line => !line.StartsWith("??", StringComparison.Ordinal));
        }
        catch { return false; }
    }

    private static bool BranchExists(string branchName)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", $"show-ref --verify --quiet refs/heads/{branchName}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var process = System.Diagnostics.Process.Start(psi);
            process?.WaitForExit();
            return process?.ExitCode == 0;
        }
        catch { return false; }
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

    private static string BuildCommitTemplate(GitHubIssueDetails issue)
    {
        var traceIds = ExtractTraceIds(issue.Body);
        return $"""
# {DevStartCommand.StripIssueTypePrefix(issue.Title)} (#{issue.Number})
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
