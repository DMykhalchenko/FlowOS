using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Finishes implementation work: validates local Git state, pushes the branch, and opens a PR
/// using issue metadata and the repository PR template.
/// Usage: flowos-github work finish --issue &lt;N&gt; [--owner &lt;o&gt;] [--repo &lt;r&gt;] [--base &lt;branch&gt;] [--template &lt;path&gt;]
/// </summary>
internal static class WorkFinishCommand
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
        var baseBranch = CommandHelper.GetOption(args, "--base") ?? "main";
        var templatePath = CommandHelper.GetOption(args, "--template") ?? ".github/pull_request_template.md";
        var reportWriter = new CommandReportWriter("work finish", CommandHelper.GetOption(args, "--report-out"));

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo. Pass them as flags or set repository.owner/name in flowos-github.config.json.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var branch = ReadCurrentBranch();
        if (branch is null)
        {
            Console.Error.WriteLine("Could not determine current branch.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var gitStateError = ValidateGitState(branch, baseBranch);
        if (gitStateError is not null)
        {
            Console.Error.WriteLine(gitStateError);
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var pushCode = PushBranch(branch);
        if (pushCode != 0)
        {
            Console.Error.WriteLine($"git push failed (exit {pushCode}). Resolve push errors before finishing.");
            await reportWriter.WriteAsync(pushCode).ConfigureAwait(false);
            return pushCode;
        }

        if (!File.Exists(templatePath))
        {
            Console.Error.WriteLine($"PR template not found: {templatePath}");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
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
        var template = new FlowOSPullRequestTemplateDefinition
        {
            FilePath = templatePath,
            Content = content,
            Sections = sections,
            RequiredSections = requiredSections,
        };

        var operation = provider.GetRequiredService<OpenPullRequestOperation>();
        var projectTitle = CommandHelper.Resolve(args, "--project", config.Project.Title);

        var result = await operation.ExecuteAsync(
            new OpenPullRequestCommand(new GitHubRepositoryRef(owner, repo), branch, baseBranch, issueNumber, template, projectTitle, config.Project.NodeId),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("PR open failed: " + string.Join(';', result.Errors));
            foreach (var e in result.Errors)
                reportWriter.AddError(e);
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var report = result.Value!;
        Console.WriteLine($"Pull request #{report.PullRequestNumber} created: {report.Url}");
        foreach (var item in report.ManualVerificationRequired)
            Console.WriteLine($"Manual Verification Required: {item}");

        LaunchCiTestBackground(report.PullRequestNumber, args);

        reportWriter.SetProcessed(1);
        reportWriter.AddInfo($"PR #{report.PullRequestNumber} created: {report.Url}");
        await reportWriter.WriteAsync(0).ConfigureAwait(false);
        return 0;
    }

    private static string? ValidateGitState(string branch, string baseBranch)
    {
        if (HasUncommittedChanges())
            return "Working tree has staged or unstaged changes. Commit all changes before finishing.";

        if (!HasCommitsAhead(branch, baseBranch))
            return $"Branch '{branch}' has no commits ahead of '{baseBranch}'. Nothing to finish.";

        return null;
    }

    private static bool HasUncommittedChanges()
    {
        // Untracked files (lines starting with "??") are not uncommitted changes.
        // Daemon-generated reports and other untracked artifacts must not block push.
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

    private static bool HasCommitsAhead(string branch, string baseBranch)
    {
        // Prefer comparing against the remote-tracking ref so a stale local base never
        // produces a false zero count. Fall back to the local ref if the remote is absent.
        var remoteRef = $"origin/{baseBranch}";
        var refToUse = RemoteRefExists(remoteRef) ? remoteRef : baseBranch;
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", $"rev-list --count {refToUse}..{branch}")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            using var process = System.Diagnostics.Process.Start(psi);
            var output = process?.StandardOutput.ReadToEnd().Trim();
            process?.WaitForExit();
            return int.TryParse(output, out var count) && count > 0;
        }
        catch { return false; }
    }

    private static bool RemoteRefExists(string remoteRef)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", $"show-ref --verify --quiet refs/remotes/{remoteRef}")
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

    private static int PushBranch(string branch)
    {
        // Suppress the pre-push CI gate — tests are run asynchronously by LaunchCiTestBackground
        // after the PR is created, so running them synchronously here would be a duplicate.
        var previousCiHook = Environment.GetEnvironmentVariable("FLOWOS_HOOK_CI");
        Environment.SetEnvironmentVariable("FLOWOS_HOOK_CI", "0");
        try
        {
            var exitCode = RunGitPassthrough($"push -u origin {branch}");
            if (exitCode == 0)
                return 0;

            // Prune stale remote refs and retry once — handles "cannot lock ref" failures
            // that occur when a same-named branch was deleted on the remote after a prior merge.
            Console.Error.WriteLine("git push failed; pruning stale remote refs and retrying...");
            RunGitPassthrough("remote prune origin");
            return RunGitPassthrough($"push -u origin {branch}");
        }
        finally
        {
            Environment.SetEnvironmentVariable("FLOWOS_HOOK_CI", previousCiHook);
        }
    }

    private static int RunGitPassthrough(string arguments)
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

    private static void LaunchCiTestBackground(int prNumber, string[] args)
    {
        // Resolve the executable path so the child process finds the same binary regardless
        // of working-directory or PATH state at the time it starts.
        var exe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
        if (string.IsNullOrWhiteSpace(exe))
        {
            Console.Error.WriteLine("[ci test] Could not resolve tool path — skipping background run.");
            return;
        }

        var repoRoot = Directory.GetCurrentDirectory();

        // Forward --owner / --repo so the child uses the same repository context.
        var ownerArg = CommandHelper.GetOption(args, "--owner") is { } o ? $" --owner {o}" : string.Empty;
        var repoArg  = CommandHelper.GetOption(args, "--repo")  is { } r ? $" --repo {r}"  : string.Empty;
        var ciArgs   = $"ci test --pr {prNumber}{ownerArg}{repoArg} --coverage --comment";

        System.Diagnostics.ProcessStartInfo psi;

        if (OperatingSystem.IsWindows())
        {
            // On Windows the running .exe holds a file lock on itself — dotnet publish cannot
            // overwrite it while this process is alive. A PowerShell wrapper launched here waits
            // for this process to exit, checks whether the binary is older than any tool source
            // file, rebuilds via dev.ps1 if stale, then runs ci test with the fresh binary.
            var scriptPath  = Path.Combine(Path.GetTempPath(), $"flowos-ci-{prNumber}-{Guid.NewGuid():N}.ps1");
            var exeEsc      = exe.Replace("'", "''");
            var repoRootEsc = repoRoot.Replace("'", "''");
            var toolsSrcDir = Path.Combine(repoRoot, "tools", "FlowOS.Tools.GitHub");
            var toolsSrcEsc = toolsSrcDir.Replace("'", "''");
            var devPs1Esc   = Path.Combine(repoRoot, "dev.ps1").Replace("'", "''");
            var scriptEsc   = scriptPath.Replace("'", "''");

            var script = $$"""
                Start-Sleep -Seconds 2
                $binary = Get-Item -LiteralPath '{{exeEsc}}'
                $latest = Get-ChildItem -LiteralPath '{{toolsSrcEsc}}' -Recurse -Filter '*.cs' |
                          Sort-Object LastWriteTime -Descending | Select-Object -First 1
                if ($null -ne $latest -and $latest.LastWriteTime -gt $binary.LastWriteTime) {
                    Write-Host '[ci] Tool source is newer than binary -- rebuilding...'
                    & '{{devPs1Esc}}' tools
                }
                & '{{exeEsc}}' {{ciArgs}}
                Remove-Item -LiteralPath '{{scriptEsc}}' -ErrorAction SilentlyContinue
                """;

            File.WriteAllText(scriptPath, script);

            psi = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                $"-NoProfile -NonInteractive -WindowStyle Hidden -File \"{scriptPath}\"")
            {
                UseShellExecute  = false,
                CreateNoWindow   = true,
                WorkingDirectory = repoRoot,
            };
        }
        else
        {
            psi = new System.Diagnostics.ProcessStartInfo(exe, ciArgs)
            {
                UseShellExecute  = false,
                CreateNoWindow   = true,
                WorkingDirectory = repoRoot,
            };
        }

        try
        {
            var proc = System.Diagnostics.Process.Start(psi);
            Console.WriteLine($"[ci test] Launched background run for PR #{prNumber} (pid={proc?.Id}).");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ci test] Failed to launch background process: {ex.Message}");
        }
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
