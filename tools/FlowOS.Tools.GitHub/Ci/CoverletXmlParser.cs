using System.Xml.Linq;

namespace FlowOS.Tools.GitHub.Ci;

public sealed record ModuleCoverage(string Name, double LineRate, double BranchRate);

public sealed record CoverletReport(
    double TotalLineRate,
    double TotalBranchRate,
    IReadOnlyList<ModuleCoverage> Modules);

public static class CoverletXmlParser
{
    public static CoverletReport? TryParse(string xmlPath)
    {
        if (!File.Exists(xmlPath))
            return null;

        try
        {
            var doc = XDocument.Load(xmlPath);
            var coverage = doc.Root;
            if (coverage is null)
                return null;

            var totalLine   = ParseRate(coverage.Attribute("line-rate")?.Value);
            var totalBranch = ParseRate(coverage.Attribute("branch-rate")?.Value);

            var modules = coverage
                .Descendants("package")
                .Select(p => new ModuleCoverage(
                    p.Attribute("name")?.Value ?? "(unknown)",
                    ParseRate(p.Attribute("line-rate")?.Value),
                    ParseRate(p.Attribute("branch-rate")?.Value)))
                .ToArray();

            return new CoverletReport(totalLine, totalBranch, modules);
        }
        catch
        {
            return null;
        }
    }

    // Merges every cobertura file in xmlPaths into a single solution-wide report.
    // Line and branch totals are derived from raw hit counts summed across files, so
    // the result is stable regardless of enumeration order and reflects the full solution.
    public static CoverletReport? MergeAll(IEnumerable<string> xmlPaths)
    {
        var files = xmlPaths
            .Select(TryParseRaw)
            .OfType<RawFile>()
            .ToList();

        if (files.Count == 0)
            return null;

        var totalLc = files.Sum(f => f.LinesCovered);
        var totalLv = files.Sum(f => f.LinesValid);
        var totalBc = files.Sum(f => f.BranchesCovered);
        var totalBv = files.Sum(f => f.BranchesValid);

        var modules = files
            .SelectMany(f => f.Modules)
            .GroupBy(m => m.Name, StringComparer.Ordinal)
            .Select(g =>
            {
                var lc = g.Sum(m => m.LinesCovered);
                var lv = g.Sum(m => m.LinesValid);
                var bc = g.Sum(m => m.BranchesCovered);
                var bv = g.Sum(m => m.BranchesValid);
                return new ModuleCoverage(
                    g.Key,
                    lv == 0 ? 0d : (double)lc / lv,
                    bv == 0 ? 0d : (double)bc / bv);
            })
            .ToArray();

        return new CoverletReport(
            totalLv == 0 ? 0d : (double)totalLc / totalLv,
            totalBv == 0 ? 0d : (double)totalBc / totalBv,
            modules);
    }

    private static RawFile? TryParseRaw(string xmlPath)
    {
        if (!File.Exists(xmlPath))
            return null;

        try
        {
            var doc = XDocument.Load(xmlPath);
            var root = doc.Root;
            if (root is null)
                return null;

            // Prefer explicit count attributes on the <coverage> root; fall back to deriving
            // them from <line> elements when the generator omits the counts (older Coverlet).
            var hasRootCounts =
                root.Attribute("lines-covered") is not null &&
                root.Attribute("lines-valid") is not null;

            long rootLc, rootLv, rootBc, rootBv;
            if (hasRootCounts)
            {
                rootLc = ParseCount(root.Attribute("lines-covered")?.Value);
                rootLv = ParseCount(root.Attribute("lines-valid")?.Value);
                rootBc = ParseCount(root.Attribute("branches-covered")?.Value);
                rootBv = ParseCount(root.Attribute("branches-valid")?.Value);
            }
            else
            {
                // Derive from all <line> elements across the document.
                var allLines = root.Descendants("line").ToList();
                (rootLc, rootLv) = SumLines(allLines);
                (rootBc, rootBv) = SumBranches(allLines);
            }

            var modules = root
                .Descendants("package")
                .Select(p =>
                {
                    var name = p.Attribute("name")?.Value ?? "(unknown)";
                    var lines = p.Descendants("line").ToList();
                    var (lc, lv) = SumLines(lines);
                    var (bc, bv) = SumBranches(lines);
                    return new RawModule(name, lc, lv, bc, bv);
                })
                .ToArray();

            return new RawFile(rootLc, rootLv, rootBc, rootBv, modules);
        }
        catch
        {
            return null;
        }
    }

    private static (long Covered, long Valid) SumLines(List<XElement> lines)
    {
        var valid = (long)lines.Count;
        var covered = lines.Count(l => ParseCount(l.Attribute("hits")?.Value) > 0);
        return (covered, valid);
    }

    private static (long Covered, long Valid) SumBranches(List<XElement> lines)
    {
        long covered = 0, valid = 0;
        foreach (var line in lines.Where(l =>
            string.Equals(l.Attribute("branch")?.Value, "True", StringComparison.OrdinalIgnoreCase)))
        {
            var cc = line.Attribute("condition-coverage")?.Value;
            if (cc is null) continue;

            // condition-coverage format: "50% (1/2)"
            var open  = cc.IndexOf('(');
            var slash = cc.IndexOf('/');
            var close = cc.IndexOf(')');
            if (open < 0 || slash < 0 || close < 0 || slash < open || close < slash)
                continue;

            if (long.TryParse(cc[(open + 1)..slash].Trim(), out var c) &&
                long.TryParse(cc[(slash + 1)..close].Trim(), out var v))
            {
                covered += c;
                valid   += v;
            }
        }

        return (covered, valid);
    }

    private static double ParseRate(string? value)
        => double.TryParse(value, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;

    private static long ParseCount(string? value)
        => long.TryParse(value, out var n) ? n : 0;

    private sealed record RawModule(
        string Name, long LinesCovered, long LinesValid, long BranchesCovered, long BranchesValid);

    private sealed record RawFile(
        long LinesCovered, long LinesValid, long BranchesCovered, long BranchesValid,
        IReadOnlyList<RawModule> Modules);
}
