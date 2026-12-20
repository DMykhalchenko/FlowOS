// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

// #4449 -- AdminResource.resx (the default, EN culture) hardcoded Ukrainian text in
// Payments.AlreadySettled/SettledOfTotal, byte-identical to AdminResource.uk.resx -- same defect class as
// #4379 (PublicResourceNoCyrillicGuardTests), a different resx file. A text-level guard catches it before
// MSBuild ever runs.
public sealed class AdminResourceNoCyrillicGuardTests
{
    private static readonly Regex Cyrillic = new(@"\p{IsCyrillic}", RegexOptions.Compiled);

    private static readonly string ResxPath = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", "AdminResource.resx");

    [Fact]
    public void NoEntryContainsCyrillicText()
    {
        var offenders = XDocument.Load(ResxPath)
            .Root!
            .Elements("data")
            .Select(d => (Name: (string?)d.Attribute("name"), Value: d.Element("value")?.Value))
            .Where(x => x.Name is not null && x.Value is not null && Cyrillic.IsMatch(x.Value))
            .Select(x => $"{x.Name} = \"{x.Value}\"")
            .ToList();

        Assert.True(offenders.Count == 0,
            "AdminResource.resx (EN) has untranslated Cyrillic text:\n" + string.Join("\n", offenders));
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

        throw new InvalidOperationException("architecture_test.repo_root_not_found");
    }
}
