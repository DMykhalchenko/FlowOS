using System.Text.Json;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class CapacityForecastCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var snapshotPath = CommandHelper.Resolve(args, "--snapshot", null);
        var outPath = CommandHelper.Resolve(args, "--out", null);
        var iterationsStr = CommandHelper.Resolve(args, "--iterations", null);
        var outPath2 = outPath;

        if (snapshotPath is null)
        {
            Console.Error.WriteLine("Missing --snapshot <path>. Provide the path to a saved state export JSON.");
            return 1;
        }

        if (!int.TryParse(iterationsStr, out var futureIterations) || futureIterations < 0)
        {
            Console.Error.WriteLine("Missing or invalid --iterations <N>. Provide a non-negative integer.");
            return 1;
        }

        if (!File.Exists(snapshotPath))
        {
            Console.Error.WriteLine($"Snapshot file not found: {snapshotPath}");
            return 1;
        }

        FlowOSGitHubStateSnapshot snapshot;
        try
        {
            var json = await File.ReadAllTextAsync(snapshotPath).ConfigureAwait(false);
            snapshot = JsonSerializer.Deserialize<FlowOSGitHubStateSnapshot>(json, JsonOptions)
                ?? throw new InvalidOperationException("Snapshot deserialized to null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read snapshot: {ex.Message}");
            return 1;
        }

        var operation = provider.GetRequiredService<ForecastDeliveryCapacityOperation>();
        var result = operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, futureIterations));

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Capacity forecast failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var forecast = result.Value!;

        foreach (var warning in forecast.Warnings)
        {
            Console.WriteLine($"[WARN] {warning}");
        }

        Console.WriteLine($"Historical iterations: {forecast.HistoricalIterationCount}");
        Console.WriteLine($"Average throughput per iteration: {forecast.AverageThroughputPerIteration:F1} size points");

        foreach (var iteration in forecast.Iterations)
        {
            Console.WriteLine($"  Iteration {iteration.IterationNumber}: {iteration.ForecastedCapacity:F1} size points");
        }

        if (outPath2 is not null)
        {
            var outputDir = Path.GetDirectoryName(outPath2);
            if (!string.IsNullOrWhiteSpace(outputDir))
                Directory.CreateDirectory(outputDir);

            await File.WriteAllTextAsync(outPath2, JsonSerializer.Serialize(forecast, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Forecast written to: {outPath2}");
        }

        return 0;
    }
}
