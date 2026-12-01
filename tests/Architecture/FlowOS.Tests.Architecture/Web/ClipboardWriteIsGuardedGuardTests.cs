// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Web;

// #11285 — navigator.clipboard.writeText rejects when the browser no longer counts the click as a user gesture (Safari, after the Blazor Server round trip). In share.js it was unguarded, so the
// JSException escaped the JS-interop call, tore down the circuit and reached the prod error alert as an S2. A refused copy is a result, never an exception: every write sits inside a try or ends in a .catch.
public sealed class ClipboardWriteIsGuardedGuardTests
{
    private const string Write = "clipboard.writeText(";

    [Fact]
    public void EveryClipboardWriteInTheAppScriptsIsInsideATry()
    {
        var js = Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/wwwroot/js");
        var unguarded = new List<string>();

        foreach (var path in Directory.EnumerateFiles(js, "*.js", SearchOption.AllDirectories).Where(p => !p.Contains($"{Path.DirectorySeparatorChar}lib{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains(Write, StringComparison.Ordinal) || lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                    continue;

                var lookBack = lines.Skip(Math.Max(0, i - 3)).Take(Math.Min(i, 3)).ToList();
                if (!lookBack.Any(l => l.Contains("try", StringComparison.Ordinal)) && !lines[i].Contains(".catch(", StringComparison.Ordinal))
                    unguarded.Add($"{Path.GetFileName(path)}:{i + 1}");
            }
        }

        Assert.Empty(unguarded);
    }

    [Fact]
    public void TheGuardSeesTheShareHelpersWrite()
    {
        var share = File.ReadAllText(Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/wwwroot/js/share.js"));

        Assert.Contains(Write, share, StringComparison.Ordinal);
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

        throw new InvalidOperationException("The repository root (FlowOS.sln) was not found.");
    }
}
