using System.Text.Json;

namespace FlowOS.Tools.GitHub.Config;

public static class FlowOSGitHubConfigLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly string[] DefaultSearchPaths =
    {
        "scripts/github/flowos-github.config.json",
        "flowos-github.config.json",
    };

    public static FlowOSGitHubConfig Load(string[] args)
    {
        var explicitPath = GetConfigArgValue(args);
        if (explicitPath is not null)
        {
            return LoadFromPath(explicitPath) ?? new FlowOSGitHubConfig();
        }

        foreach (var candidate in DefaultSearchPaths)
        {
            var loaded = LoadFromPath(candidate);
            if (loaded is not null)
            {
                return loaded;
            }
        }

        return new FlowOSGitHubConfig();
    }

    private static FlowOSGitHubConfig? LoadFromPath(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var text = File.ReadAllText(path);
            return JsonSerializer.Deserialize<FlowOSGitHubConfig>(text, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static string? GetConfigArgValue(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--config", StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
