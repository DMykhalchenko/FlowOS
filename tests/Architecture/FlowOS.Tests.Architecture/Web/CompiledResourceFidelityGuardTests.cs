using System.Globalization;
using System.Resources;
using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #2992 (epic #2986). A whole class of UI defect exists only AFTER compilation, which is why neither of
/// our gates could see it: a test that reads <c>.resx</c> as text sees what the author wrote, and a
/// screenshot sees pixels — and the thing that actually reaches the user is neither.
///
/// Proven by #2976, not imagined. <c>StudioSettings.Saved</c> was declared twice with different values;
/// MSBuild keeps the FIRST and drops the rest with a warning nobody reads, so the quiet «Збережено»
/// confirmation that #2943's own merge title promised was <b>absent from the compiled resources
/// entirely</b>. Every existing test passed throughout, because a test asserting the KEY resolves does
/// pass — the key resolves, just to the other string.
///
/// So this asks the artifact, through the exact path the running app uses: a
/// <see cref="ResourceManager"/> over the built assembly and its satellite assemblies. Not the files in
/// <c>obj/</c> — those are one more intermediate to be wrong about. If the app would render it, this sees
/// it; if this sees it, that is what the app renders.
/// </summary>
public sealed class CompiledResourceFidelityGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string LocalizationDir =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web.UI", "Resources", "Localization");

    // The assembly under test — reached through a type that lives in it, so the reference is checked at
    // compile time rather than by string.
    private static readonly System.Reflection.Assembly WebAssembly = typeof(FlowOS.Web.Localization.SharedResource).Assembly;

    public static TheoryData<string> ResourceFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(LocalizationDir, "*.resx"))
            data.Add(Path.GetFileName(file));
        return data;
    }

    [Theory]
    [MemberData(nameof(ResourceFiles))]
    public void EveryDeclaredStringSurvivesCompilation(string fileName)
    {
        var (baseName, culture) = SplitCultureSuffix(fileName);
        var manager = new ResourceManager($"FlowOS.Web.Resources.Localization.{baseName}", WebAssembly);

        var declared = XDocument
            .Load(Path.Combine(LocalizationDir, fileName))
            .Root!
            .Elements("data")
            .Select(d => (Name: (string?)d.Attribute("name"), Value: d.Element("value")?.Value))
            .Where(x => !string.IsNullOrEmpty(x.Name) && x.Value is not null)
            .ToList();

        Assert.NotEmpty(declared);

        var lost = new List<string>();
        foreach (var (name, value) in declared)
        {
            var compiled = manager.GetString(name!, culture);

            // A value that was declared and cannot be read back never reaches a user. Whether it was
            // dropped as a duplicate, renamed, or lost to a build ordering quirk does not change the
            // consequence, so the guard does not try to distinguish them — it reports what is missing.
            if (!string.Equals(compiled, value, StringComparison.Ordinal))
                lost.Add($"{name}: declared \"{Trim(value!)}\" · compiled \"{Trim(compiled ?? "<absent>")}\"");
        }

        Assert.True(lost.Count == 0,
            $"{fileName}: {lost.Count} declared string(s) do not survive compilation, so the app renders "
          + "something other than what the file says. A duplicate key is the usual cause — MSBuild keeps "
          + "the FIRST declaration, emits MSB3568, and drops the rest (#2976).\n  "
          + string.Join("\n  ", lost));
    }

    // "AdminResource.uk.resx" → (AdminResource, uk) · "AdminResource.resx" → (AdminResource, invariant).
    private static (string BaseName, CultureInfo Culture) SplitCultureSuffix(string fileName)
    {
        var withoutExtension = Path.GetFileNameWithoutExtension(fileName);
        var lastDot = withoutExtension.LastIndexOf('.');
        if (lastDot < 0) return (withoutExtension, CultureInfo.InvariantCulture);

        var suffix = withoutExtension[(lastDot + 1)..];
        try
        {
            var culture = CultureInfo.GetCultureInfo(suffix);
            return (withoutExtension[..lastDot], culture);
        }
        catch (CultureNotFoundException)
        {
            // A dot that is part of the name, not a culture — treat the whole thing as the base name.
            return (withoutExtension, CultureInfo.InvariantCulture);
        }
    }

    private static string Trim(string value) =>
        value.Length <= 60 ? value : value[..57] + "…";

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
