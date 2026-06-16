using System;
using System.Linq;

namespace FlowOS.Tools.GitHub.Cli;

internal static class FlowOSGitHubProgram
{
    internal static string[] NormalizeArgs(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("flowos-github", StringComparison.OrdinalIgnoreCase))
        {
            return args.Skip(1).ToArray();
        }

        return args;
    }

    internal static bool IsHelpRequest(string[] args)
    {
        if (args.Length == 0)
        {
            return true;
        }

        foreach (var arg in args)
        {
            if (arg == "--help" || arg == "-h" || arg.Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    internal static string? ResolveToken(string[] args)
        => ResolveRepoToken(args);

    /// <summary>
    /// Token for repository-level GraphQL queries (issues, PRs, labels, milestones).
    /// Prefers GITHUB_TOKEN — the automatic Actions token always has repository access in CI.
    /// </summary>
    internal static string? ResolveRepoToken(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--token" && i + 1 < args.Length)
                return args[i + 1];
        }

        foreach (var v in new[] { "GITHUB_TOKEN", "GH_TOKEN", "FLOWOS_GITHUB_TOKEN", "GITHUB_PAT" })
        {
            var env = Environment.GetEnvironmentVariable(v);
            if (!string.IsNullOrWhiteSpace(env))
                return env;
        }

        return null;
    }

    /// <summary>
    /// Token for GitHub Projects v2 queries and mutations.
    /// Prefers FLOWOS_GITHUB_TOKEN — a PAT with project scope.
    /// Falls back to GITHUB_TOKEN when no project-scoped PAT is configured.
    /// </summary>
    internal static string? ResolveProjectToken(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--token" && i + 1 < args.Length)
                return args[i + 1];
        }

        foreach (var v in new[] { "FLOWOS_GITHUB_TOKEN", "GITHUB_PAT", "GH_TOKEN", "GITHUB_TOKEN" })
        {
            var env = Environment.GetEnvironmentVariable(v);
            if (!string.IsNullOrWhiteSpace(env))
                return env;
        }

        return null;
    }

    internal static void PrintHelp()
    {
        Console.WriteLine("Usage: flowos-github <command> [options]");
        Console.WriteLine("  Config defaults are loaded from scripts/github/flowos-github.config.json (or --config <path>). ");
        Console.WriteLine("  Explicit args always override config defaults.");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        Console.WriteLine("  auth check [--capabilities] [--owner <o>] [--repo <r>] [--project <title>] [--out <dir>]");
        Console.WriteLine("  issue create --title <t> [--body <b>|--body-file <path>] --label <type:*> --label <priority:P*> --label <domain:*> --milestone <m> [--parent <N>] [--related-issue <ref>] [--owner <o>] [--repo <r>] [--no-related-docs] (--confirm | --dry-run)");
        Console.WriteLine("  issue read --issue <number> [--owner <o>] [--repo <r>]");
        Console.WriteLine("  issue list [--label <l>]... [--milestone <m>] [--state open|closed|all] [--limit <N>] [--json] [--owner <o>] [--repo <r>]");
        Console.WriteLine("  issue export --owner <owner> --repo <repo> --issue <number> --out <path>");
        Console.WriteLine("  issue audit --owner <owner> --repo <repo> --issue <number>");
        Console.WriteLine("  issue normalize --owner <owner> --repo <repo> --issue <number> [--dry-run]");
        Console.WriteLine("  relation ensure --owner <owner> --repo <repo> --parent <number> --child <number> [--relation-mode NativePreferred|NativeOnly|BodyMirrorOnly] [--dry-run]");
        Console.WriteLine("  relation audit --owner <owner> --repo <repo> --map <path> --out <path>");
        Console.WriteLine("  label sync --owner <owner> --repo <repo> --taxonomy <path> [--dry-run]");
        Console.WriteLine("  project sync --owner <owner> --repo <repo> --project <title> [--dry-run]");
        Console.WriteLine("  pr evidence --owner <owner> --repo <repo> --pr <number> --out <path>");
        Console.WriteLine("  pr validate --owner <owner> --repo <repo> --pr <number> [--template <path>] [--out <path>]");
        Console.WriteLine("  pr open --owner <owner> --repo <repo> --issue <number> [--branch <b>] [--base <b>] [--template <path>]");
        Console.WriteLine("  issue sync --owner <owner> --repo <repo> --issue <number> [--project <title>]");
        Console.WriteLine("  dev start --owner <owner> --repo <repo> --issue <number> [--base <branch>]");
        Console.WriteLine("  state export [--owner <owner>] [--repo <repo>] [--out <path>] [--project <title>]");
        Console.WriteLine("  drift detect [--owner <owner>] [--repo <repo>] [--backlog-map <path>] [--project <title>] [--out <path>] [--json-out <path>]");
        Console.WriteLine("  drift plan [--drift <json-path>] [--out <path>]");
        Console.WriteLine("  relation repair [--owner <o>] [--repo <r>] [--backlog-map <path>] [--out <json>] [--apply --confirm]");
        Console.WriteLine("  relation apply [--owner <o>] [--repo <r>] [--plan <json>] [--confirm]");
        Console.WriteLine("  backlog normalize [--owner <o>] [--repo <r>] [--out <dir>]");
        Console.WriteLine("  process audit [--owner <o>] [--repo <r>] [--project <title>] [--field-map <path>] [--backlog-map <path>] [--out <dir>]");
        Console.WriteLine("  milestone normalize [--owner <o>] [--repo <r>] [--roadmap <path>] [--out <dir>] [--apply --confirm]");
        Console.WriteLine("  trace audit --snapshot <path> [--out <md>] [--json-out <json>]");
        Console.WriteLine();
        Console.WriteLine("Hints:");
        Console.WriteLine("  Use 'flowos-github <command>' for normal CLI usage.");
        Console.WriteLine("  When using dotnet run, pass either 'flowos-github <command>' or '<command>'.");
    }
}
