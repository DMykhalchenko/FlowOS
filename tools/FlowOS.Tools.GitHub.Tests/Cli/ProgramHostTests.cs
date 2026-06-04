using FlowOS.Tools.GitHub.Cli;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

public sealed class ProgramHostTests
{
    [Fact]
    public void ResolveRepoToken_PrefersGitHubTokenOverFlowOsToken()
    {
        using var env = new EnvironmentScope(
            ("GITHUB_TOKEN", "actions-token"),
            ("FLOWOS_GITHUB_TOKEN", "flowos-token"),
            ("GH_TOKEN", null),
            ("GITHUB_PAT", null));

        var token = FlowOSGitHubProgram.ResolveRepoToken([]);

        Assert.Equal("actions-token", token);
    }

    [Fact]
    public void ResolveProjectToken_PrefersFlowOsTokenOverActionsToken()
    {
        using var env = new EnvironmentScope(
            ("FLOWOS_GITHUB_TOKEN", "flowos-token"),
            ("GITHUB_TOKEN", "actions-token"),
            ("GH_TOKEN", null),
            ("GITHUB_PAT", null));

        var token = FlowOSGitHubProgram.ResolveProjectToken([]);

        Assert.Equal("flowos-token", token);
    }

    [Fact]
    public void ResolveToken_UsesExplicitTokenFirst()
    {
        using var env = new EnvironmentScope(
            ("FLOWOS_GITHUB_TOKEN", "flowos-token"),
            ("GITHUB_TOKEN", "actions-token"));

        var token = FlowOSGitHubProgram.ResolveToken(["--token", "explicit-token"]);

        Assert.Equal("explicit-token", token);
    }

    private sealed class EnvironmentScope : IDisposable
    {
        private readonly Dictionary<string, string?> _previous = new(StringComparer.Ordinal);

        public EnvironmentScope(params (string Name, string? Value)[] variables)
        {
            foreach (var (name, value) in variables)
            {
                _previous[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, value);
            }
        }

        public void Dispose()
        {
            foreach (var (name, value) in _previous)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }
}
