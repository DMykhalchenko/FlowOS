using System.Text.Json;
using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Prints the image version derived from local git (no GitHub token required).
/// Usage: flowos-github deploy version [--format text|json]
/// </summary>
internal static class DeployVersionCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static int Execute(string[] args)
    {
        var format = CommandHelper.Resolve(args, "--format", null, "text");

        ImageVersion version;
        try
        {
            version = new DeployBuildOperation().ResolveVersion();
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"deploy version failed: {ex.Message}");
            return 1;
        }

        if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine(JsonSerializer.Serialize(version, JsonOptions));
            return 0;
        }

        Console.WriteLine($"semver:  {version.SemVer}");
        Console.WriteLine($"sha:     {version.ShortSha}");
        Console.WriteLine($"release: {version.IsRelease.ToString().ToLowerInvariant()}");
        Console.WriteLine($"tags:    {string.Join(", ", version.Tags)}");
        return 0;
    }
}
