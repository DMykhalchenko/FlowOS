namespace FlowOS.Tests.Architecture;

// flowos-ops#1559. Two files decide line endings and they must agree, or CI fails on one platform and
// passes on another with identical content:
//
//   .gitattributes  decides what git WRITES to the working tree  (`* text=auto eol=lf`)
//   .editorconfig   decides what `dotnet format` DEMANDS of it   (`end_of_line`)
//
// Neither is wrong alone; the defect is the disagreement, and it is invisible on Linux. `end_of_line`
// was absent from .editorconfig entirely, so the formatter fell back to the platform default — LF on
// Linux, CRLF on Windows. That was survivable only while a Windows clone also got CRLF from git's own
// `core.autocrlf=true`: checkout and formatter agreed by coincidence, per platform.
//
// FlowOS#4869 committed `.gitattributes`, which is correct on its own terms — a repository should
// decide its own line endings rather than inherit the platform's. It also removed the coincidence,
// and on the Windows build node left LF files in front of a formatter asking for CRLF. Measured
// there, 2026-09-01: `format` failed demanding CRLF on a branch whose content was fine.
//
// So this guard asserts the PAIR, not either line. Changing one of them alone is the defect, and the
// message says which one moved.
public class EditorConfigLineEndingTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void TheFormatterAndGitAgreeOnLineEndings()
    {
        var declared = EndOfLineForAllFiles();

        Assert.True(
            declared is not null,
            "`.editorconfig` declares no `end_of_line` for `[*]`, so `dotnet format` falls back to the "
            + "PLATFORM default — LF on Linux, CRLF on Windows. Identical content then passes on one "
            + "build node and fails on another (flowos-ops#1559).");

        var gitattributes = File.ReadAllText(Path.Combine(RepoRoot, ".gitattributes"));

        Assert.True(
            gitattributes.Contains("eol=lf", StringComparison.Ordinal),
            "`.gitattributes` no longer checks files out as LF, but `.editorconfig` still demands "
            + $"`end_of_line = {declared}`. Whatever git writes must be what the formatter accepts — "
            + "change both or neither.");

        Assert.Equal("lf", declared);
    }

    // Deliberately reads the `[*]` section rather than the whole file: a value under a narrower
    // section would leave every other tracked file back on the platform default, which is the state
    // this guard exists to reject.
    private static string? EndOfLineForAllFiles()
    {
        var inAllFilesSection = false;

        foreach (var raw in File.ReadAllLines(Path.Combine(RepoRoot, ".editorconfig")))
        {
            var line = raw.Trim();

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inAllFilesSection = line == "[*]";
                continue;
            }

            if (!inAllFilesSection || !line.StartsWith("end_of_line", StringComparison.Ordinal))
                continue;

            var separator = line.IndexOf('=');
            if (separator > 0)
                return line[(separator + 1)..].Trim().ToLowerInvariant();
        }

        return null;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
