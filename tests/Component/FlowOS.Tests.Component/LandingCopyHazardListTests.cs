// SPDX-License-Identifier: Apache-2.0
using System.Xml.Linq;

namespace FlowOS.Tests.Component;

// #11809 — the hazard list of the landing copy (docs/ui/pages/index/spec.md → Copy v5): the words of the Home.* keys, in both
// languages, say none of what the product does not do. The list is the spec's, so a word added there is added here.
public sealed class LandingCopyHazardListTests
{
    private static readonly string[] Banned =
    [
        "назавжди", "нуль відсотків", "без комісій", "за хвилину", "за один день", "від пів години", "SMS", "значк", "терапі", "реабілітац", "Apache",
        "forever", "zero percent", "badge", "therapy", "rehabilitation", "half an hour", "in a minute", "in a day",
    ];

    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void NoLandingKey_SaysWhatTheHazardListForbids(string resx)
    {
        // The English list names the catalogue's own discipline names (LandingDisciplinesInTaxonomyTests), which are keys, not copy.
        var values = Landing(resx).Where(kv => kv.Key != "Home.ScopeDisciplines" || resx.EndsWith(".uk.resx", StringComparison.Ordinal)).ToDictionary();
        Assert.True(values.Count > 200, $"{resx}: only {values.Count} Home.* keys read");

        var hits = values.SelectMany(kv => Banned.Where(w => kv.Value.Contains(w, StringComparison.OrdinalIgnoreCase)).Select(w => $"{kv.Key}: {w}")).ToArray();

        Assert.True(hits.Length == 0, $"{resx}: {string.Join("; ", hits)}");
    }

    [Fact]
    public void TheCheckCanFail()
    {
        Assert.Contains(Banned, w => "Безкоштовно назавжди".Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, string> Landing(string resx)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        var path = Path.Combine(dir ?? throw new InvalidOperationException("FlowOS.sln not found"), "src/Web/FlowOS.Web.UI/Resources/Localization", resx);

        return XDocument.Load(path).Root!.Elements("data")
            .Where(d => ((string)d.Attribute("name")!).StartsWith("Home.", StringComparison.Ordinal))
            .ToDictionary(d => (string)d.Attribute("name")!, d => d.Element("value")?.Value ?? string.Empty);
    }
}
