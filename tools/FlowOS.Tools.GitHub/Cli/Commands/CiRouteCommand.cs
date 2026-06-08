using System.Text.Json;
using FlowOS.Tools.GitHub.Ci;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Derives a CI test-routing decision from git diff and issue labels.
/// Usage: flowos-github ci route [--diff-base &lt;ref&gt;] [--label &lt;l&gt;] [--out &lt;path&gt;] [--format text|json]
/// </summary>
internal static class CiRouteCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var diffBase = CommandHelper.GetOption(args, "--diff-base");
        var labels = CommandHelper.GetAll(args, "--label");
        var outPath = CommandHelper.GetOption(args, "--out");
        var format = CommandHelper.Resolve(args, "--format", null, "text");

        var operation = provider.GetRequiredService<CiRouteOperation>();
        var result = operation.Execute(labels, diffBase);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("CI route failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var route = result.Value!;

        if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
        {
            var json = JsonSerializer.Serialize(route, JsonOptions);
            Console.WriteLine(json);

            if (outPath is not null)
            {
                var dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrWhiteSpace(dir))
                    Directory.CreateDirectory(dir);
                await File.WriteAllTextAsync(outPath, json).ConfigureAwait(false);
                Console.Error.WriteLine($"CI route written to: {outPath}");
            }

            return 0;
        }

        // Text summary
        if (route.SkipTests)
        {
            Console.WriteLine($"skip-tests: true");
            Console.WriteLine($"reason: {route.SkipReason}");
            Console.WriteLine($"run-format: {route.RunFormat}");
        }
        else
        {
            Console.WriteLine($"skip-tests: false");
            Console.WriteLine($"run-unit: {route.RunUnit}");
            Console.WriteLine($"run-integration: {route.RunIntegration}");
            Console.WriteLine($"run-architecture: {route.RunArchitecture}");
            Console.WriteLine($"run-format: {route.RunFormat}");

            if (route.AffectedModules.Count > 0)
                Console.WriteLine($"affected-modules: {string.Join(", ", route.AffectedModules)}");
            else
                Console.WriteLine("affected-modules: all (broad change)");

            if (route.TestProjectGlobs.Count > 0)
            {
                Console.WriteLine("test-project-globs:");
                foreach (var glob in route.TestProjectGlobs)
                    Console.WriteLine($"  {glob}");
            }
        }

        if (outPath is not null)
        {
            var json = JsonSerializer.Serialize(route, JsonOptions);
            var dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(outPath, json).ConfigureAwait(false);
            Console.Error.WriteLine($"CI route written to: {outPath}");
        }

        return 0;
    }
}
