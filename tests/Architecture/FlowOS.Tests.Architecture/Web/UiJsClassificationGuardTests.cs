// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #11828 (net11 task 1.4). The UI is to leave the host for a Razor class library, and the JavaScript splits along the same line: a file loaded by a
// <script src> belongs to the host's document, a file a component imports as an ES module travels with that component. That line was a count in the
// inventory (docs/architecture/ui-rcl-inventory.md) and nothing held it. ui-js-classification.txt now names every wwwroot/js file with its class, and
// these tests fail when a file has no line, a line has no file, or a file is loaded the other way from what its line says: a module that gains a
// <script src> is a host file now and cannot be moved with its component; a host file that a component imports cannot stay behind.
public sealed class UiJsClassificationGuardTests
{
    private const string ManifestFile = "tests/Architecture/FlowOS.Tests.Architecture/Web/Baselines/ui-js-classification.txt";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string[] Classes = ["host", "module", "outside"];

    private static readonly string[] ShellValues = ["yes", "web-only"];

    [Fact]
    public void EveryJsFileHasOneLine_AndEveryLineHasAFile()
    {
        var manifest = ReadManifest();
        var files = JsFiles();

        var unclassified = files.Except(manifest.Keys, StringComparer.Ordinal).ToList();
        var stale = manifest.Keys.Except(files, StringComparer.Ordinal).ToList();

        Assert.True(
            unclassified.Count == 0 && stale.Count == 0,
            $"Add a line to {ManifestFile} for: [{string.Join(", ", unclassified)}]. Remove the line of a file that is gone: [{string.Join(", ", stale)}].");
    }

    [Fact]
    public void EveryFileIsLoadedTheWayItsLineSays()
    {
        var manifest = ReadManifest();
        var sources = Sources();
        var problems = new List<string>();

        foreach (var (name, entry) in manifest)
        {
            var actual = Detect(name, sources);
            if (actual != entry.Class)
                problems.Add($"{name}.js is {actual} in the code and `{entry.Class}` in the manifest. Change the line, or the way the file is loaded.");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void NoFileIsBothAScriptAndAnImportedModule()
    {
        var sources = Sources().Values.ToList();
        var both = JsFiles()
            .Where(name => sources.Any(t => ScriptTag(name).IsMatch(t)) && sources.Any(t => ModuleReference(name).IsMatch(t)))
            .ToList();

        Assert.True(both.Count == 0, $"A file is loaded by a <script src> and imported as a module, so it belongs to neither side: [{string.Join(", ", both)}].");
    }

    [Fact]
    public void EveryLineHasAKnownClassAndShellValue_AndAReason()
    {
        var problems = new List<string>();
        foreach (var (name, entry) in ReadManifest())
        {
            if (!Classes.Contains(entry.Class, StringComparer.Ordinal))
                problems.Add($"{name}: class `{entry.Class}` is not one of {string.Join(", ", Classes)}.");

            var shellOk = entry.Class == "module" ? ShellValues.Contains(entry.Shell, StringComparer.Ordinal) : entry.Shell == "-";
            if (!shellOk)
                problems.Add($"{name}: shell `{entry.Shell}` does not fit class `{entry.Class}` (a module is {string.Join(" or ", ShellValues)}, anything else `-`).");

            if (entry.Why.Length < 10)
                problems.Add($"{name}: say what the file is in a few words.");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void AWebOnlyModuleIsImportedOnlyByName_NeverByPathOrScriptTag()
    {
        var sources = Sources();
        foreach (var name in ReadManifest().Where(e => e.Value.Shell == "web-only").Select(e => e.Key))
        {
            var byPath = new Regex(@"js/" + Regex.Escape(name) + @"\.js", RegexOptions.CultureInvariant);
            var offenders = sources.Where(s => byPath.IsMatch(s.Value) && !s.Key.EndsWith("OptionalJsModule.cs", StringComparison.Ordinal))
                .Select(s => s.Key).Where(k => !k.EndsWith("AssetVersion.cs", StringComparison.Ordinal)).ToList();
            Assert.True(offenders.Count == 0, $"{name} is web-only: a shell replaces it by supplying a file of the same name, so it is imported by name through OptionalJsModule, never by a path. Named by path in: {string.Join(", ", offenders)}");
            Assert.Contains(sources, s => ModuleReference(name).IsMatch(s.Value));
        }
    }

    [Fact]
    public void AWebOnlyModuleExportsExactlyWhatTheShellContractRecords()
    {
        var contract = File.ReadAllLines(Path.Combine(RepoRoot, "tests/Architecture/FlowOS.Tests.Architecture/Web/Baselines/ui-js-web-only-contract.txt"))
            .Where(l => l.Length > 0 && l[0] != '#')
            .Select(l => l.Split('|', 2, StringSplitOptions.TrimEntries))
            .ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);

        var webOnly = ReadManifest().Where(e => e.Value.Shell == "web-only").Select(e => e.Key).OrderBy(n => n, StringComparer.Ordinal).ToList();
        Assert.Equal(webOnly, contract.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList());

        foreach (var name in webOnly)
        {
            var text = File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/wwwroot/js", name + ".js"));
            var exports = Regex.Matches(text, @"^export\s+(?:async\s+)?function\s+(\w+)", RegexOptions.Multiline)
                .Select(m => m.Groups[1].Value).OrderBy(n => n, StringComparer.Ordinal);
            Assert.Equal(contract[name], string.Join(", ", exports));
        }
    }

    // #13923: a module of the library that the app does not carry answers 404 there, and the import is optional, so the key it serves is simply dead («Ще» of a teacher's card opened nothing).
    private static readonly Dictionary<string, string> NotInTheApp = new(StringComparer.Ordinal)
    {
        ["address-map-picker"] = "the map of an address: its Leaflet files are the host's, and no page of the app has it",
        ["schedule-days"] = "the public schedule of a teacher: the web's page",
        ["submit-form"] = "posts the bank's checkout form from the document: the app opens the payment in the browser",
    };

    [Fact]
    public void EveryModuleTheLibraryImportsIsInTheApp()
    {
        var project = File.ReadAllText(Path.Combine(RepoRoot, "src/App/FlowOS.App/FlowOS.App.csproj"));
        var library = Path.Combine(RepoRoot, "src/Web/FlowOS.Web.UI");
        var sources = Directory.EnumerateFiles(library, "*.*", SearchOption.AllDirectories)
            .Where(p => p.EndsWith(".razor", StringComparison.Ordinal) || p.EndsWith(".cs", StringComparison.Ordinal))
            .Where(p => !Path.GetRelativePath(library, p).Replace('\\', '/').Split('/').Any(d => d is "obj" or "bin"))
            .Select(File.ReadAllText).ToList();

        var imported = ReadManifest().Where(e => e.Value is { Class: "module", Shell: "yes" }).Select(e => e.Key)
            .Where(name => sources.Any(t => ModuleReference(name).IsMatch(t))).ToList();
        var carried = imported.Where(name => project.Contains($@"js\{name}.js", StringComparison.Ordinal)).ToList();

        Assert.Contains("sheet-swipe", carried);
        Assert.Equal(NotInTheApp.Keys.Order(StringComparer.Ordinal), imported.Except(carried, StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheDetectorTellsAScriptTagFromAModuleImport()
    {
        Assert.Matches(ScriptTag("theme"), "<script src=\"js/theme.js?v=1\"></script>");
        Assert.DoesNotMatch(ScriptTag("theme"), "await OptionalJsModule.ImportAsync(JS, \"theme\", Logger);");
        Assert.Matches(ModuleReference("share"), "await OptionalJsModule.ImportAsync(JS, \"share\", Logger);");
        Assert.Matches(ModuleReference("share"), "JS.InvokeAsync<IJSObjectReference>(\"import\", \"./js/share.js\");");
        Assert.Matches(ModuleReference("geo-suggest"), "? \"./js/places-autocomplete.js\" : \"./js/geo-suggest.js\";");
        Assert.DoesNotMatch(ModuleReference("share"), "<script src=\"js/share.js\"></script>");
        Assert.DoesNotMatch(ModuleReference("geo-suggest"), "// js/install-prompt.js, js/geo-suggest.js, js/landing-reveal.js");
        Assert.DoesNotMatch(ModuleReference("theme"), "await OptionalJsModule.ImportAsync(JS, \"theme-extra\", Logger);");
    }

    private static string Detect(string name, Dictionary<string, string> sources)
    {
        if (sources.Values.Any(t => ScriptTag(name).IsMatch(t)))
            return "host";

        return sources.Values.Any(t => ModuleReference(name).IsMatch(t)) ? "module" : "outside";
    }

    private static Regex ScriptTag(string name)
        => new(@"src=""/?js/" + Regex.Escape(name) + @"\.js", RegexOptions.CultureInvariant);

    // An import names the module in code: OptionalJsModule.ImportAsync(js, "name"), a quoted path ("./js/name.js", "js/name.js?v="), or `ModuleName = "name"`.
    // A name in a comment is not one, and neither is the src of a <script> tag (the ScriptTag half).
    private static Regex ModuleReference(string name)
        => new(
            @"ImportAsync\([^)]*""" + Regex.Escape(name) + @"""|(?<!src=)""(\./|/)?js/" + Regex.Escape(name) + @"\.js|ModuleName\s*=\s*""" + Regex.Escape(name) + @"""",
            RegexOptions.CultureInvariant);

    private static List<string> JsFiles()
        => WebSources.Enumerate(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/wwwroot/js"), "*.js")
            .Select(p => Path.GetFileNameWithoutExtension(p))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    private static Dictionary<string, string> Sources()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var web = Path.Combine(RepoRoot, "src/Web/FlowOS.Web");
        foreach (var path in WebSources.Enumerate(web, "*.*", SearchOption.AllDirectories))
        {
            if (!path.EndsWith(".razor", StringComparison.Ordinal) && !path.EndsWith(".cs", StringComparison.Ordinal))
                continue;

            var relative = WebSources.Relative(web, path).Replace('\\', '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("wwwroot/", StringComparison.Ordinal))
                continue;

            result[relative] = File.ReadAllText(path);
        }

        return result;
    }

    private static Dictionary<string, (string Class, string Shell, string Why)> ReadManifest()
    {
        var result = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(Path.Combine(RepoRoot, ManifestFile)))
        {
            if (line.Trim().Length == 0 || line.StartsWith('#'))
                continue;

            var parts = line.Split('|', 4, StringSplitOptions.TrimEntries);
            Assert.True(parts.Length == 4, $"A line of the manifest is `name | class | shell | what it is`: {line}");
            Assert.True(result.TryAdd(parts[0], (parts[1], parts[2], parts[3])), $"{parts[0]} has two lines in the manifest.");
        }

        return result;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
