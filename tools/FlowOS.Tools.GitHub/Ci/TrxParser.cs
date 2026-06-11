using System.Xml.Linq;
using FlowOS.Tools.GitHub.Ci.Models;

namespace FlowOS.Tools.GitHub.Ci;

/// <summary>
/// Aggregates VSTest <c>.trx</c> result files into a per-category <see cref="CiTestBreakdown"/>.
/// A solution-wide <c>dotnet test</c> writes one trx per test project (default unique names), so all
/// trx in the results directory are parsed and merged. The category is inferred from each test's
/// <c>className</c> (its namespace mirrors the project name, e.g. <c>FlowOS.Tests.Unit.*</c>).
/// </summary>
public static class TrxParser
{
    public static CiTestBreakdown ParseDirectory(string resultsDirectory)
    {
        if (!Directory.Exists(resultsDirectory))
            return CiTestBreakdown.Empty;

        var tallies = NewTallies();
        var any = false;
        foreach (var trx in Directory.EnumerateFiles(resultsDirectory, "*.trx", SearchOption.AllDirectories))
        {
            string xml;
            try { xml = File.ReadAllText(trx); }
            catch { continue; }
            any |= Accumulate(xml, tallies);
        }

        return any ? ToBreakdown(tallies) : CiTestBreakdown.Empty;
    }

    /// <summary>Parses a single trx document (testable without the filesystem).</summary>
    public static CiTestBreakdown ParseXml(string xml)
    {
        var tallies = NewTallies();
        return Accumulate(xml, tallies) ? ToBreakdown(tallies) : CiTestBreakdown.Empty;
    }

    public static CiTestCategory Categorize(string className)
    {
        if (className.Contains(".Tests.Unit.", StringComparison.Ordinal)) return CiTestCategory.Unit;
        if (className.Contains(".Tests.Integration.", StringComparison.Ordinal)) return CiTestCategory.Integration;
        if (className.Contains(".Tests.Component", StringComparison.Ordinal)) return CiTestCategory.Component;
        if (className.Contains(".Tests.Architecture", StringComparison.Ordinal)) return CiTestCategory.Architecture;
        if (className.Contains(".E2E.", StringComparison.Ordinal) || className.Contains(".UI.E2E", StringComparison.Ordinal)) return CiTestCategory.E2E;
        return CiTestCategory.Other;
    }

    private static bool Accumulate(string xml, Dictionary<CiTestCategory, int[]> tallies)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch { return false; }

        var root = doc.Root;
        if (root is null)
            return false;

        XNamespace ns = root.GetDefaultNamespace();

        // testId → className, from the test definitions.
        var classByTestId = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var ut in doc.Descendants(ns + "UnitTest"))
        {
            var id = (string?)ut.Attribute("id");
            var className = (string?)ut.Element(ns + "TestMethod")?.Attribute("className");
            if (id is { Length: > 0 } && className is { Length: > 0 })
                classByTestId[id] = className;
        }

        var any = false;
        foreach (var r in doc.Descendants(ns + "UnitTestResult"))
        {
            var outcome = (string?)r.Attribute("outcome") ?? "";
            var testId = (string?)r.Attribute("testId");
            var className = testId is not null && classByTestId.TryGetValue(testId, out var c)
                ? c
                : (string?)r.Attribute("testName") ?? "";

            var category = Categorize(className);
            var slot = tallies[category];
            switch (outcome)
            {
                case "Passed": slot[0]++; break;
                case "Failed" or "Timeout" or "Aborted" or "Error": slot[1]++; break;
                default: slot[2]++; break; // NotExecuted / Inconclusive / NotRunnable / …
            }

            any = true;
        }

        return any;
    }

    private static Dictionary<CiTestCategory, int[]> NewTallies()
        => Enum.GetValues<CiTestCategory>().ToDictionary(c => c, _ => new int[3]);

    private static CiTestBreakdown ToBreakdown(Dictionary<CiTestCategory, int[]> tallies)
        => new(Enum.GetValues<CiTestCategory>()
            .Select(c => new CiCategoryResult(c, tallies[c][0], tallies[c][1], tallies[c][2]))
            .ToList());
}
