// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #6839 / #6891 — the hero's discipline line is ONE line of «·»-separated plain-ink words under the city. The
// cut to what fits is CSS (a one-line box that clips whole words), so what the markup must guarantee is: every
// discipline is a word of its own, in order, carrying no element colour, after the city, with no «+N» marker and
// no separate truncation paragraph. Canon: docs/ui/components/PractitionerDetail/spec.md → "Disciplines in the
// hero". Supersedes #5318's count cap.
public sealed class PractitionerDetailDisciplineEyebrowTests : FlowOSTestContext
{
    private static PractitionerFeedItemDto Row(IReadOnlyList<string> disciplines) => new(
        Guid.NewGuid(), "Олена", AvatarRef: null, Disciplines: disciplines, Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять");

    [Fact]
    public void EachDiscipline_IsOneWordOfItsOwn_InOrder()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(["Цигун", "Тай-цзи", "Йога"])));

        Assert.Equal(["Цигун", "Тай-цзи", "Йога"], cut.FindAll(".prd-hero-ctx .prd-disc").Select(d => d.TextContent));
    }

    [Fact]
    public void EveryWord_IsPlainInk_CarryingNoElement()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(["Цигун", "Тай-цзи", "Йога"])));

        Assert.All(cut.FindAll(".prd-hero-ctx .prd-disc"), d => Assert.False(d.HasAttribute("data-element")));
    }

    [Fact]
    public void Disciplines_SitUnderTheCity_WhichSitsUnderTheName()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(["Цигун"])));

        Assert.Equal(
            ["prd-hero-title", "prd-hero-meta", "prd-hero-ctx"],
            cut.Find(".prd-hero-id").Children.Select(e => e.ClassName));
    }

    [Fact]
    public void ManyDisciplines_AreAllEmitted_NoOverflowMarker_NoSeparateParagraph()
    {
        var disciplines = Enumerable.Range(0, 40).Select(i => $"D{i}").ToList();

        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(disciplines)));

        Assert.Equal(40, cut.FindAll(".prd-hero-ctx .prd-disc").Count);
        Assert.DoesNotContain("+", cut.Find(".prd-hero-ctx").TextContent);
        Assert.Empty(cut.FindAll(".prd-disciplines"));
    }

    [Fact]
    public void NoDisciplines_NoEyebrow()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row([])));

        Assert.Empty(cut.FindAll(".prd-hero-ctx"));
    }
}
