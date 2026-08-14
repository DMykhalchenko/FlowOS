namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// The set of .resx files the resx guards assert over, and the repo-root resolution they share.
///
/// <para>
/// Extracted when a second guard (<see cref="ElementVocabularyResxGuardTests"/>) needed the same
/// enumeration as <see cref="ResxDuplicateKeyGuardTests"/>. Two copies of "which files count" is how one
/// guard silently stops covering a folder the other one gained.
/// </para>
/// </summary>
internal static class ResxSurface
{
    internal static readonly string RepoRoot = FindRepoRoot();

    /// <summary>
    /// Every authored .resx under src/ and tests/. Build output can hold copies of a .resx, and a stale
    /// copy of an already-fixed file would fail a guard against a path nobody can fix — the source it was
    /// copied from is correct — so obj/ and bin/ are excluded.
    /// </summary>
    internal static IEnumerable<string> EnumerateAuthored()
    {
        foreach (var root in new[] { "src", "tests" })
        {
            var path = Path.Combine(RepoRoot, root);
            if (!Directory.Exists(path))
                continue;

            foreach (var file in Directory.EnumerateFiles(path, "*.resx", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                 || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                    continue;

                yield return file;
            }
        }
    }

    internal static string Relative(string file) => Path.GetRelativePath(RepoRoot, file);

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
