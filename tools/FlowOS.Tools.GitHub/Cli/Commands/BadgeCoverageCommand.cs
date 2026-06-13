using FlowOS.Tools.GitHub.Badge;
using FlowOS.Tools.GitHub.Ci;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class BadgeCoverageCommand
{
    public static int Execute(string[] args)
    {
        var xmlPath = CommandHelper.GetOption(args, "--xml-path");
        if (xmlPath is null)
        {
            Console.Error.WriteLine("Missing --xml-path <path>. Usage: flowos-github badge coverage --xml-path <path>");
            return 1;
        }

        if (!File.Exists(xmlPath))
        {
            Console.Error.WriteLine($"Coverage XML not found: {xmlPath}");
            return 1;
        }

        var report = CoverletXmlParser.TryParse(xmlPath);
        if (report is null)
        {
            Console.Error.WriteLine($"Could not parse coverage XML: {xmlPath}");
            return 1;
        }

        Console.WriteLine(BadgeOperation.Serialize(BadgeOperation.CoverageBadge(report.TotalLineRate)));
        return 0;
    }
}
