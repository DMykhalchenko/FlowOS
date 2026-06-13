namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Brand guard (brand-mark.md, TRC-BRAND-WORDMARK-001): the mark is the word "flow" — no kanji
/// (no 忍) anywhere in the UI. The logo is <c>FlowWordmark</c>; decorative glyphs use FlowIcon.
/// Fails if a kanji character is reintroduced into any Web component.
/// </summary>
public sealed class NoKanjiInUiGuardTests
{
    private static readonly string ComponentsRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    [Fact]
    public void WebComponents_ContainNoKanji()
    {
        var offenders = Directory
            .EnumerateFiles(ComponentsRoot, "*.razor", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(file => ContainsCjkIdeograph(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(FindRepoRoot(), file).Replace('\\', '/'))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"No kanji/CJK ideographs allowed in the UI (brand-mark.md). Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    // CJK Unified Ideographs block (covers 忍 and any other han character).
    private static bool ContainsCjkIdeograph(string text) =>
        text.Any(c => c >= '一' && c <= '鿿');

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
