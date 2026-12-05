// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #12147 layer 14 — the grouping of the public «Попит» (the owner's rulings of 05.12).
public sealed class PublicDemandTests
{
    private static OpenSeekRow Row(
        Guid? student = null, string? city = "kyiv", string? district = null, SeekDays days = SeekDays.Tuesday,
        PartsOfDay parts = PartsOfDay.Evening, SeekLevel? level = null, SessionFormat format = SessionFormat.Group) =>
        new(student ?? Guid.NewGuid(), "Yin", format, city, district, days, parts, null, level);

    [Fact]
    public void TwoPeople_OrOnePersonThreeTimes_AreNoGroup()
    {
        var one = Guid.NewGuid();

        Assert.Empty(PublicDemand.Group([Row(), Row()]));
        Assert.Empty(PublicDemand.Group([Row(one), Row(one), Row(one)]));
        Assert.Equal(3, Assert.Single(PublicDemand.Group([Row(), Row(), Row()])).People);
    }

    [Fact]
    public void District_IsNamedOnlyWhenThreeNamedIt()
    {
        Assert.Null(Assert.Single(PublicDemand.Group([Row(district: "podil"), Row(district: "podil"), Row()])).District);
        Assert.Equal("podil", Assert.Single(PublicDemand.Group([Row(district: "podil"), Row(district: "podil"), Row(district: "podil")])).District);
    }

    [Fact]
    public void Days_AreTheTwoMostFrequent_AndATieGoesToTheEarlierDay()
    {
        var group = Assert.Single(PublicDemand.Group(
            [Row(days: SeekDays.Friday), Row(days: SeekDays.Friday), Row(days: SeekDays.Monday | SeekDays.Sunday)]));

        Assert.Equal(SeekDays.Friday | SeekDays.Monday, group.Days);
    }

    [Fact]
    public void Beginners_NeedAMajorityAndThreePeople()
    {
        OpenSeekRow New() => Row(level: SeekLevel.Beginner);

        Assert.True(Assert.Single(PublicDemand.Group([New(), New(), New()])).Beginners);
        Assert.False(Assert.Single(PublicDemand.Group([New(), New(), Row()])).Beginners);
        Assert.False(Assert.Single(PublicDemand.Group([New(), New(), New(), Row(), Row(), Row()])).Beginners);
    }

    [Fact]
    public void Online_HasNoCity_AndInPersonWithoutOneIsNotCounted()
    {
        var online = Assert.Single(PublicDemand.Group(
            [Row(city: null, format: SessionFormat.Online), Row(city: null, format: SessionFormat.Online), Row(city: "lviv", format: SessionFormat.Online)]));

        Assert.Null(online.City);
        Assert.Empty(PublicDemand.Group([Row(city: null), Row(city: null), Row(city: null)]));
    }
}
