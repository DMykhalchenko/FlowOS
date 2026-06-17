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
        => Load(args, Directory.GetCurrentDirectory(), Environment.GetEnvironmentVariable);

    /// <summary>
    /// Testable seam: the two ambient inputs — the base directory for default-config discovery and
    /// the environment-variable reader for <c>FLOWOS_*</c> overrides — are injected so tests are
    /// hermetic (a temp dir + a no-op env reader) without mutating process CWD/env. The public
    /// <see cref="Load(string[])"/> binds these to the real process ambient.
    /// </summary>
    internal static FlowOSGitHubConfig Load(string[] args, string baseDirectory, Func<string, string?> getEnv)
    {
        FlowOSGitHubConfig base_ = new();

        var explicitPath = GetConfigArgValue(args);
        if (explicitPath is not null)
        {
            base_ = LoadFromPath(explicitPath) ?? base_;
        }
        else
        {
            foreach (var candidate in DefaultSearchPaths)
            {
                var loaded = LoadFromPath(Path.Combine(baseDirectory, candidate));
                if (loaded is not null)
                {
                    base_ = loaded;
                    break;
                }
            }
        }

        return ApplyEnvOverrides(base_, getEnv);
    }

    private static FlowOSGitHubConfig ApplyEnvOverrides(FlowOSGitHubConfig config, Func<string, string?> getEnv)
    {
        var owner        = getEnv("FLOWOS_REPO_OWNER");
        var name         = getEnv("FLOWOS_REPO_NAME");
        var nodeId       = getEnv("FLOWOS_PROJECT_NODE_ID");
        var projectTitle = getEnv("FLOWOS_PROJECT_TITLE");

        if (string.IsNullOrWhiteSpace(owner) && string.IsNullOrWhiteSpace(name)
            && string.IsNullOrWhiteSpace(nodeId) && string.IsNullOrWhiteSpace(projectTitle))
        {
            return config;
        }

        return new FlowOSGitHubConfig
        {
            Repository = new RepositoryConfig
            {
                Owner = string.IsNullOrWhiteSpace(owner) ? config.Repository.Owner : owner,
                Name  = string.IsNullOrWhiteSpace(name)  ? config.Repository.Name  : name,
            },
            Project = new ProjectConfig
            {
                Title  = string.IsNullOrWhiteSpace(projectTitle) ? config.Project.Title  : projectTitle,
                NodeId = string.IsNullOrWhiteSpace(nodeId)       ? config.Project.NodeId : nodeId,
            },
            Paths = config.Paths,
        };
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
