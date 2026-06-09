using System.Text.Json;
using FlowOS.Tools.GitHub.Ci;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Shows the local result of the last `ci test` run for a given PR.
/// Usage: flowos-github ci status --pr &lt;N&gt; [--source &lt;root&gt;]
/// Reads from .tmp/flowos/ci-results/pr-{N}.json written by CiNotifier.
/// </summary>
internal static class CiStatusCommand
{
    public static Task<int> ExecuteAsync(string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--pr", out var prNumber))
        {
            Console.Error.WriteLine("Missing --pr <N>.");
            return Task.FromResult(1);
        }

        var sourceRoot = CommandHelper.GetOption(args, "--source") ?? Directory.GetCurrentDirectory();
        var path = Path.Combine(sourceRoot, ".tmp", "flowos", "ci-results", $"pr-{prNumber}.json");

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"No CI result found for PR #{prNumber}. Run `flowos-github ci test --pr {prNumber}` first.");
            return Task.FromResult(1);
        }

        CiResultRecord? record;
        try
        {
            record = JsonSerializer.Deserialize<CiResultRecord>(File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not parse result file: {ex.Message}");
            return Task.FromResult(1);
        }

        if (record is null)
        {
            Console.Error.WriteLine("Result file is empty or malformed.");
            return Task.FromResult(1);
        }

        var icon = record.Success ? "✅" : "❌";
        var age = DateTimeOffset.UtcNow - record.CompletedAt;
        var ageStr = age.TotalMinutes < 1 ? "just now"
            : age.TotalHours < 1 ? $"{(int)age.TotalMinutes}m ago"
            : $"{(int)age.TotalHours}h {age.Minutes}m ago";

        Console.WriteLine($"{icon} PR #{record.PrNumber} — {(record.Success ? "PASSED" : "FAILED")}");
        Console.WriteLine($"   {record.Passed} passed · {record.Failed} failed · {record.Total} total");
        Console.WriteLine($"   Completed {ageStr} ({record.CompletedAt:yyyy-MM-dd HH:mm} UTC)");

        return Task.FromResult(record.Success ? 0 : 1);
    }
}
