namespace FlowOS.Tools.GitHub.Ci.Models;

public sealed record CiRouteResult
{
    /// <summary>All changed files are documentation-only — tests can be safely skipped.</summary>
    public bool DocsOnly { get; init; }

    /// <summary>No code tests should run. True when DocsOnly is true.</summary>
    public bool SkipTests { get; init; }

    /// <summary>Human-readable reason tests are skipped, or null when tests run.</summary>
    public string? SkipReason { get; init; }

    public bool RunUnit { get; init; }
    public bool RunIntegration { get; init; }
    public bool RunArchitecture { get; init; }
    public bool RunFormat { get; init; }

    /// <summary>
    /// Module names that should be tested, derived from labels and diff combined.
    /// Empty means all modules (broad change or no filtering possible).
    /// </summary>
    public IReadOnlyList<string> AffectedModules { get; init; } = [];

    /// <summary>
    /// xUnit test project glob patterns matching AffectedModules.
    /// Suitable for <c>dotnet test --filter</c> or project path globs.
    /// Empty when all test projects should run.
    /// </summary>
    public IReadOnlyList<string> TestProjectGlobs { get; init; } = [];

    /// <summary>Modules inferred from domain:* labels.</summary>
    public IReadOnlyList<string> LabelDerivedModules { get; init; } = [];

    /// <summary>Modules inferred from changed source paths.</summary>
    public IReadOnlyList<string> DiffDerivedModules { get; init; } = [];

    /// <summary>Changed files that triggered this routing decision.</summary>
    public IReadOnlyList<string> ChangedFiles { get; init; } = [];
}
