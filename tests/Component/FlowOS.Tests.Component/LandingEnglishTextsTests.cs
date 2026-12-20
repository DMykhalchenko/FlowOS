// SPDX-License-Identifier: Apache-2.0
using System.Xml.Linq;
using Xunit;

namespace FlowOS.Tests.Component;

// #7688 (owner 2026-11-05) — the English texts of the landing's «Напрями» and the footer labels of the two legal documents: pinned as the owner ruled them.
public sealed class LandingEnglishTextsTests
{
    private static readonly string ResourcePath = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", "PublicResource.resx");

    private static string English(string key) =>
        XDocument.Load(ResourcePath).Root!.Elements("data").Single(d => (string?)d.Attribute("name") == key).Element("value")!.Value;

    [Theory]
    [InlineData("Home.DirAud4", "Pregnancy")]
    [InlineData("Home.DirAudSoon", "Dashed ones are coming soon")]
    [InlineData("Home.Dir2Note", "led by a specialist; only the host sees who attends · soon")]
    [InlineData("Home.Dir3Lines", "pre-hospital care · tactical medicine · civil protection")]
    [InlineData("Home.FooterOffer", "Public offer")]
    [InlineData("Home.FooterRefunds", "Refunds")]
    public void EnglishText_IsAsTheOwnerRuled(string key, string expected) => Assert.Equal(expected, English(key));

    [Fact]
    public void FooterLabels_DoNotChangeTheTitlesOfTheDocumentsThemselves()
    {
        Assert.Equal("Public Offer", English("Legal.Offer.Title"));
        Assert.Equal("Refund Policy", English("Legal.RefundPolicy.Title"));
    }
}
