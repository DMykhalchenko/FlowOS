// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #5318 — the discipline eyebrow renders ABOVE the essence line (FlowCard: fc-studio, then fc-title),
// so an unbounded join is exactly the reported bug: a profile with ~40 disciplines turned it into a
// wall of text that pushed the practitioner's name off the visible card.
public sealed class PractitionerFeedItemDtoTests
{
    [Fact]
    public void StudioName_DisciplinesAtCap_JoinsAllWithNoOverflowMarker()
    {
        var disciplines = Enumerable.Range(0, DisciplineSelectionLimit.Max).Select(i => $"D{i}").ToList();
        var dto = Create(disciplines);

        var eyebrow = ((IEventFeedItem)dto).StudioName;

        Assert.Equal(string.Join(" · ", disciplines), eyebrow);
    }

    [Fact]
    public void StudioName_DisciplinesOverCap_TruncatesWithOverflowCount()
    {
        var disciplines = Enumerable.Range(0, DisciplineSelectionLimit.Max + 5).Select(i => $"D{i}").ToList();
        var dto = Create(disciplines);

        var eyebrow = ((IEventFeedItem)dto).StudioName;

        Assert.Equal(string.Join(" · ", disciplines.Take(DisciplineSelectionLimit.Max)) + " +5", eyebrow);
    }

    private static PractitionerFeedItemDto Create(IReadOnlyList<string> disciplines) => new(
        ActorId: Guid.NewGuid(),
        DisplayName: "Olena",
        AvatarRef: null,
        Disciplines: disciplines,
        Element: null,
        City: null,
        Classes: [],
        ProfileCreatedUtc: DateTimeOffset.UtcNow,
        SubLine: "Поки без занять");
}
