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

    private static double ParseRate(string? value)
        => double.TryParse(value, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
}
