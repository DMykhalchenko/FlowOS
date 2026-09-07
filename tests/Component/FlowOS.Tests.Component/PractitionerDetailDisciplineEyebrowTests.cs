// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #5318 — `.prd-hero-ctx` carries no nowrap/overflow/clamp, unlike FlowCard's `.fc-studio`, so an
// unbounded discipline join here is the actual reported wall-of-text bug (Zenbook's review on PR
// #5324 traced it off the feed-row surface the first pass of this fix bounded, onto this one).
public sealed class PractitionerDetailDisciplineEyebrowTests : FlowOSTestContext
{
    private static PractitionerFeedItemDto Row(IReadOnlyList<string> disciplines) => new(
        Guid.NewGuid(), "Олена", AvatarRef: null, Disciplines: disciplines, Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять");

    [Fact]
    public void DisciplinesAtCap_EyebrowJoinsAllWithNoOverflowMarker()
    {
        var disciplines = Enumerable.Range(0, DisciplineSelectionLimit.Max).Select(i => $"D{i}").ToList();

        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(disciplines)));

        Assert.Equal(string.Join(" · ", disciplines), cut.Find(".prd-hero-ctx").TextContent);
    }

    [Fact]
    public void DisciplinesOverCap_EyebrowTruncatesWithOverflowCount()
    {
        var disciplines = Enumerable.Range(0, DisciplineSelectionLimit.Max + 5).Select(i => $"D{i}").ToList();

        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(disciplines)));

        var expected = string.Join(" · ", disciplines.Take(DisciplineSelectionLimit.Max)) + " +5";
        Assert.Equal(expected, cut.Find(".prd-hero-ctx").TextContent);
    }
}
