using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Auth;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class AuthCheckCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.HasFlag(args, "--capabilities"))
        {
            return await RunSimpleCheckAsync(provider).ConfigureAwait(false);
        }

        return await RunCapabilityCheckAsync(provider, args).ConfigureAwait(false);
    }

    private static async Task<int> RunSimpleCheckAsync(IServiceProvider provider)
    {
        var client = provider.GetRequiredService<IGitHubGraphQlClient>();
        var result = await client.QueryAsync("AuthCheck", GraphQlQueries.AuthCheck, null, CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Authentication check failed.");
            return 1;
        }

        if (result.Value!.HasErrors)
        {
            Console.Error.WriteLine("Authentication failed: " + string.Join(';', result.Value.Errors.Select(e => e.Message)));
            return 1;
        }

        Console.WriteLine("Authentication succeeded.");
        return 0;
    }

    private static async Task<int> RunCapabilityCheckAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var operation = provider.GetRequiredService<AuthCapabilityCheckOperation>();

        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var project = CommandHelper.Resolve(args, "--project", config.Project.Title);
        var outDir = CommandHelper.Resolve(args, "--out", config.Paths.AuthCapabilityOutput, ".tmp/flowos/auth/capabilities");

        GitHubRepositoryRef? repoRef = owner is not null && repo is not null
            ? new GitHubRepositoryRef(owner, repo)
            : null;

        Console.WriteLine("Running capability check...");

        var report = await operation.CheckAsync(
            tokenPresent: true,
            repository: repoRef,
            projectTitle: project,
            cancellationToken: CancellationToken.None
        ).ConfigureAwait(false);

        PrintReport(report);

        Directory.CreateDirectory(outDir!);
        var mdPath = Path.Combine(outDir!, "capabilities.md");
        var jsonPath = Path.Combine(outDir!, "capabilities.json");

        await File.WriteAllTextAsync(mdPath, RenderMarkdown(report)).ConfigureAwait(false);
        await File.WriteAllTextAsync(jsonPath, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);

        Console.WriteLine($"Report written to: {mdPath}");
        Console.WriteLine($"JSON written to:   {jsonPath}");

        return report.BaselineOk ? 0 : 1;
    }

    private static void PrintReport(AuthCapabilityReport report)
    {
        Console.WriteLine($"Repository: {report.Repository}");
        Console.WriteLine($"Token:      {(report.TokenPresent ? "present" : "MISSING")}");
        Console.WriteLine($"Baseline:   {(report.BaselineOk ? "OK" : "FAILED")}");
        Console.WriteLine();

        foreach (var cap in report.Capabilities)
        {
            var icon = cap.Status switch
            {
                CapabilityStatus.Available => "[OK]     ",
                CapabilityStatus.Unavailable => "[FAIL]   ",
                CapabilityStatus.Unknown => "[UNKNOWN]",
                _ => "         "
            };
            var reason = cap.Reason is not null ? $" — {cap.Reason}" : string.Empty;
            Console.WriteLine($"  {icon} {cap.Name}{reason}");
        }

        Console.WriteLine();
    }

    private static string RenderMarkdown(AuthCapabilityReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS GitHub Auth Capability Report");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt:O}");
        sb.AppendLine($"**Repository:** {report.Repository}");
        sb.AppendLine($"**Token:** {(report.TokenPresent ? "present" : "MISSING")}");
        sb.AppendLine($"**Baseline:** {(report.BaselineOk ? "OK" : "FAILED")}");
        sb.AppendLine();
        sb.AppendLine("## Capabilities");
        sb.AppendLine();
        sb.AppendLine("| Capability | Status | Notes |");
        sb.AppendLine("|-----------|--------|-------|");

        foreach (var cap in report.Capabilities)
        {
            var status = cap.Status switch
            {
                CapabilityStatus.Available => "✓ Available",
                CapabilityStatus.Unavailable => "✗ Unavailable",
                CapabilityStatus.Unknown => "? Unknown",
                _ => cap.Status.ToString()
            };
            var reason = cap.Reason ?? string.Empty;
            sb.AppendLine($"| {cap.Name} | {status} | {reason} |");
        }

        if (!report.BaselineOk)
        {
            sb.AppendLine();
            sb.AppendLine("## Baseline Failures");
            sb.AppendLine();
            sb.AppendLine("The following required capabilities are unavailable:");
            foreach (var cap in report.Capabilities.Where(c => c.Status == CapabilityStatus.Unavailable))
            {
                sb.AppendLine($"- **{cap.Name}**: {cap.Reason}");
            }
        }

        return sb.ToString();
    }
}
