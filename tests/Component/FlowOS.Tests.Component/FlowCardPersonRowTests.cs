// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8239 (board ActualPractitioners, owner 2026-10-28) — a teacher in the «Викладачі» facet is a PERSON card, with a class or without one: never the one-line class row
// of Release.Feed.ClassRow (which drew the class — studio, title, time, seats — and not the person), and never a clock or a seat meter on a human being.
public sealed class FlowCardPersonRowTests : FlowOSTestContext
{
    private static PractitionerFeedItemDto Person(bool withClass)
    {
        var start = new DateTimeOffset(2099, 6, 2, 16, 0, 0, TimeSpan.Zero);
        PractitionerClassDto[] classes = withClass
            ? [new(Guid.NewGuid(), "Вечірня віньяса", start, start.AddHours(1), "Простір Дихання", 14, 3)]
            : [];
        return new PractitionerFeedItemDto(
            Guid.NewGuid(), "Марія Бондар", AvatarRef: null, Disciplines: ["Віньяса", "Скрипка"], Element: "Wood", City: null, Classes: classes,
            ProfileCreatedUtc: new DateTimeOffset(2099, 5, 1, 0, 0, 0, TimeSpan.Zero), SubLine: withClass ? null : "Поки без занять")
        {
            NextClassLine = withClass ? "завтра, 19:00 · Вечірня віньяса" : null,
        };
    }

    private IRenderedComponent<FlowCard> RenderCard(PractitionerFeedItemDto item, bool classRowFlag)
    {
        if (classRowFlag)
            Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.FeedClassRow));

        return Render<FlowCard>(p => p.Add(x => x.Item, item));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APersonWithAClass_IsAPersonCard_WhetherOrNotTheClassRowFlagIsOn(bool classRowFlag)
    {
        var cut = RenderCard(Person(withClass: true), classRowFlag);

        Assert.NotEmpty(cut.FindAll(".fc-card"));
        Assert.Empty(cut.FindAll(".cr"));
        Assert.Equal("Марія Бондар", cut.Find(".fc-title").TextContent.Trim());
        Assert.Equal("Віньяса · Скрипка", cut.Find(".fc-studio").TextContent.Trim());
        Assert.Equal("завтра, 19:00 · Вечірня віньяса", cut.Find(".fc-practice-name").TextContent.Trim());
        Assert.Contains("fc-practice-name--next", cut.Find(".fc-practice-name").ClassName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APersonCard_HasNoClockAndNoSeatMeter(bool classRowFlag)
    {
        var cut = RenderCard(Person(withClass: true), classRowFlag);

        Assert.Empty(cut.FindAll(".fc-rtime"));
        Assert.Empty(cut.FindAll(".fc-dot"));
        Assert.Empty(cut.FindAll(".fc-cap-count"));
        Assert.Empty(cut.FindAll(".fc-cap-full"));
    }

    [Fact]
    public void APersonWithNoClass_ReadsThatThereIsNone()
    {
        var cut = RenderCard(Person(withClass: false), classRowFlag: true);

        Assert.Empty(cut.FindAll(".cr"));
        Assert.Equal("Марія Бондар", cut.Find(".fc-title").TextContent.Trim());
        Assert.Equal("Поки без занять", cut.Find(".fc-practice-name").TextContent.Trim());
        Assert.DoesNotContain("fc-practice-name--next", cut.Find(".fc-practice-name").ClassName);
    }
}
