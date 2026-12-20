// SPDX-License-Identifier: Apache-2.0
using System.Xml.Linq;

namespace FlowOS.Tests.Component;

// #11812 — the search-result line of /pricing says none of what the hazard list of the landing spec forbids
// (docs/ui/pages/index/spec.md → Copy v5): the free tier is not promised «назавжди» in a description a visitor reads before the page.
public sealed class PricingMetaDescriptionTests
{
    private static readonly string[] Banned = ["назавжди", "нуль відсотків", "без комісій", "forever", "zero percent"];

    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void PricingMetaDescription_SaysNoneOfTheHazardWords(string resx)
    {
        var text = Description(resx);

        Assert.False(string.IsNullOrWhiteSpace(text), $"{resx}: Pricing.MetaDescription is empty or missing");
        Assert.DoesNotContain(Banned, w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TheCheckCanFail()
    {
        Assert.Contains(Banned, w => "a free-forever tier".Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    private static string Description(string resx)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        var path = Path.Combine(dir ?? throw new InvalidOperationException("FlowOS.sln not found"), "src/Web/FlowOS.Web.UI/Resources/Localization", resx);

        return XDocument.Load(path).Root!.Elements("data")
            .Where(d => (string)d.Attribute("name")! == "Pricing.MetaDescription")
            .Select(d => d.Element("value")?.Value ?? string.Empty)
            .SingleOrDefault() ?? string.Empty;
    }
}
