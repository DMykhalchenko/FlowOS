namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// ADR-0026 (#7452): no module publishes a live signal. A module raises a domain event; a Web-composed outbox handler
/// turns it into a signal. The contract lives in <c>BuildingBlocks.Application.LiveSignals</c> and the implementation
/// in Web, so a module COULD reference it — nothing in the dependency graph forbids that edge — and this is what does.
/// </summary>
/// <remarks>
/// The reason is not tidiness. A module that publishes a signal decides, inside its own domain code, which screens of
/// which person to wake, and an event handler in Web is the one place where that mapping, the privacy of the recipient and
/// the failure rule (an outbox handler must never throw) are written once. Two modules each doing it would make three.
/// </remarks>
public sealed class LiveSignalsArePublishedOnlyFromWebGuardTests
{
    [Fact]
    public void NoModule_ReferencesTheLiveSignalsContract()
    {
        var root = FindRepoRoot();
        var offenders = Directory.EnumerateFiles(Path.Combine(root, "src", "Modules"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(path => File.ReadAllText(path).Contains("LiveSignals", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A module references live signals; only a Web-composed outbox handler publishes one (ADR-0026):\n"
            + string.Join('\n', offenders));
    }

    // The control: the scan above can say «no» because nothing is there — or because it looked in the wrong place.
    // The same scan, pointed at Web where the implementation lives, must find it.
    [Fact]
    public void TheScan_DoesSeeLiveSignals_WhereTheyAreMeantToBe()
    {
        var root = FindRepoRoot();
        var inWeb = Directory.EnumerateFiles(Path.Combine(root, "src", "Web", "FlowOS.Web", "LiveSignals"), "*.cs", SearchOption.TopDirectoryOnly)
            .Count(path => File.ReadAllText(path).Contains("LiveSignals", StringComparison.Ordinal));
        var inKernel = Directory.EnumerateFiles(
                Path.Combine(root, "src", "BuildingBlocks", "FlowOS.BuildingBlocks.Application", "LiveSignals"), "*.cs")
            .Count();

        Assert.True(inWeb >= 3, $"expected the Web implementation files to name LiveSignals, found {inWeb}");
        Assert.True(inKernel >= 4, $"expected the kernel contract files, found {inKernel}");
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("The repository root (FlowOS.sln) was not found above " + AppContext.BaseDirectory);
    }
}
