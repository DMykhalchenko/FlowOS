// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #6839 — the hero's discipline line is ONE line of «·»-separated words, each coloured by the element its
// discipline is bound to. The cut to what fits is CSS (a one-line box that clips whole words), so what the
// markup must guarantee is: every discipline is a word of its own, in order, carrying its element, with no
// «+N» marker and no separate truncation paragraph. Canon: docs/ui/components/PractitionerDetail/spec.md →
// "Disciplines in the hero". Supersedes #5318's count cap.
public sealed class PractitionerDetailDisciplineEyebrowTests : FlowOSTestContext
{
    private static PractitionerFeedItemDto Row(
        IReadOnlyList<string> disciplines, IReadOnlyList<string?>? elements = null) => new(
            Guid.NewGuid(), "Олена", AvatarRef: null, Disciplines: disciplines, Element: "Wood",
            City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
            SubLine: "Поки без занять", DisciplineElements: elements);

    [Fact]
    public void EachDiscipline_IsOneWordOfItsOwn_InOrder()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(["Цигун", "Тай-цзи", "Йога"])));

        Assert.Equal(["Цигун", "Тай-цзи", "Йога"], cut.FindAll(".prd-hero-ctx .prd-disc").Select(d => d.TextContent));
    }

    [Fact]
    public void EachWord_CarriesItsOwnElement()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner,
            Row(["Цигун", "Тай-цзи", "Йога", "Дихання", "Масаж"], ["Wood", "Fire", "Earth", "Metal", "Water"])));

        Assert.Equal(
            ["wood", "fire", "earth", "metal", "water"],
            cut.FindAll(".prd-hero-ctx .prd-disc").Select(d => d.GetAttribute("data-element")));
    }

    // A discipline with no binding — a missing entry, a null, or a value that is not one of the five — has
    // no element value at all, so the stylesheet leaves it in the neutral ink. Never a guessed colour.
    [Fact]
    public void UnboundDiscipline_CarriesNoElement()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner,
            Row(["Цигун", "Тай-цзи", "Йога"], ["Wood", null])));

        Assert.Equal(
            ["wood", "", ""],
            cut.FindAll(".prd-hero-ctx .prd-disc").Select(d => d.GetAttribute("data-element")));
    }

    [Fact]
    public void UnknownElement_CarriesNoElement()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(["Цигун"], ["Aether"])));

        Assert.Equal("", cut.Find(".prd-hero-ctx .prd-disc").GetAttribute("data-element"));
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
