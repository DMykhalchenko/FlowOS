using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// #2469 — A COMPONENT THE APP NEVER MOUNTS IS DEAD CODE WITH MORE SYNTAX.
//
// Seven of them had accumulated in Components/Shared, each carrying a spec that read as live. That is
// worse than plain dead code, because the spec is the BAIT: a future implementer looking for "the loading
// screen" finds `FlowLoadingScreen`, finds a spec marked spec-done, and reuses a component that has never
// once rendered.
//
// AGENTS.md forbids committing commented-out code for exactly this reason. An uncalled component is the
// same defect wearing a `.razor` extension — and nothing in the build says a word: it compiles, it may
// even have tests, and it is unreachable. That is the defect class this repo keeps finding the hard way.
//
// So the rule is enforced rather than remembered: a shared component either has a caller, or it is not in
// the tree. There is no third state where the code is dead and the spec is alive.
public sealed class DeadComponentGuardTests
{
    [Fact]
    public void EverySharedComponent_HasAtLeastOneCallSite()
    {
        var root = FindRepoRoot();
        var sharedDir = Path.Combine(root, "src", "Web", "FlowOS.Web", "Components", "Shared");
        var markup = WebSources
            .Enumerate(Path.Combine(root, "src"), "*.razor", SearchOption.AllDirectories)
            .ToDictionary(f => f, File.ReadAllText, StringComparer.OrdinalIgnoreCase);

        // A page written out as plain HTML is mounted from C#, not from markup (#13981: the app draws AppOldBrowser without Blazor).
        var writtenOut = WebSources
            .Enumerate(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .Where(code => code.Contains("RenderComponentAsync<", StringComparison.Ordinal))
            .ToList();

        var dead = new List<string>();
        foreach (var component in WebSources.Enumerate(sharedDir, "*.razor"))
        {
            var name = Path.GetFileNameWithoutExtension(component);

            // A component is used when some OTHER markup file MOUNTS it. Its own file does not count, and
            // neither does prose: a comment naming a component is exactly how two of these hid in plain
            // sight (`FlowRing.razor` mentioned `SettingsCategoryDrum`; `CrmClientDetail.razor` mentioned
            // `CrmClientCard`) while nothing rendered either.
            var used = markup.Any(pair =>
                !string.Equals(pair.Key, component, StringComparison.OrdinalIgnoreCase) &&
                MountsComponent(pair.Value, name))
                || writtenOut.Any(code => code.Contains($"RenderComponentAsync<{name}>(", StringComparison.Ordinal));

            if (!used)
                dead.Add(name);
        }

        Assert.True(dead.Count == 0,
            "Shared components with ZERO call sites. Delete them and mark the spec retired (#2469), or give "
            + "them a real caller — a dead component with a live spec is bait:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, dead.Select(d => "  " + d))}");
    }

    private static bool MountsComponent(string markup, string name)
    {
        var i = 0;
        while ((i = markup.IndexOf('<' + name, i, StringComparison.Ordinal)) >= 0)
        {
            var after = i + 1 + name.Length;
            // `<FlowCard ` / `<FlowCard/>` / `<FlowCard>` — but never `<FlowCardHeader`, a different type.
            if (after >= markup.Length || markup[after] is ' ' or '\r' or '\n' or '\t' or '/' or '>')
                return true;
            i = after;
        }

        return false;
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
