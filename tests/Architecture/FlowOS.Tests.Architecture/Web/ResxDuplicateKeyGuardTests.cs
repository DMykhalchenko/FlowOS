using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #2976. A duplicate <c>name=</c> in a .resx is not a build error — MSBuild emits MSB3568
/// ("Duplicate resource name … is not allowed, ignored") and keeps the FIRST declaration, so the later
/// value never reaches the compiled .resources at all.
///
/// That failure mode is invisible to every test we had, because a test that asserts the KEY resolves
/// still passes: the key does resolve, just to the other string. #2943 declared
/// <c>StudioSettings.Saved</c> twice with different values ("Saved" vs "Settings saved.") and shipped
/// the opposite of what its own merge title promised — verified by unpacking the built
/// AdminResource.uk.resources, where the intended short string was absent entirely.
///
/// So the guard is on the whole resx surface rather than the one key: it costs the same and catches
/// every future duplicate, not just this one.
/// </summary>
public sealed class ResxDuplicateKeyGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void NoResxDeclaresTheSameKeyTwice()
    {
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(
                     Path.Combine(RepoRoot, "src"), "*.resx", SearchOption.AllDirectories))
        {
            // Build output can hold copies of a .resx. A stale copy of an already-fixed file would fail
            // this guard against a path nobody can fix, because the source it was copied from is correct.
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
             || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var duplicates = XDocument.Load(file)
                .Root!
                .Elements("data")
                .Select(d => (string?)d.Attribute("name"))
                .Where(n => !string.IsNullOrEmpty(n))
                .GroupBy(n => n!, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToArray();

            if (duplicates.Length > 0)
                offenders.Add($"{Path.GetRelativePath(RepoRoot, file)}: {string.Join(", ", duplicates)}");
        }

        Assert.True(offenders.Count == 0,
            "Duplicate resource keys silently drop every declaration but the first, so the string the "
          + "code asks for is not the string it gets:\n  " + string.Join("\n  ", offenders));
    }

    [Theory]
    [InlineData("AdminResource.resx", "Saved")]
    [InlineData("AdminResource.uk.resx", "Збережено")]
    public void StudioSettingsSaved_KeepsThePerFieldWording(string fileName, string expected)
    {
        // #2943 asked for per-field feedback and its merge title names the wording ("a quiet «Збережено»
        // confirmation"). Assert the VALUE, not the key's presence — the key was never the thing that broke.
        var value = XDocument
            .Load(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Resources", "Localization", fileName))
            .Root!
            .Elements("data")
            .Single(d => (string?)d.Attribute("name") == "StudioSettings.Saved")
            .Element("value")!
            .Value;

        Assert.Equal(expected, value);
    }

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
