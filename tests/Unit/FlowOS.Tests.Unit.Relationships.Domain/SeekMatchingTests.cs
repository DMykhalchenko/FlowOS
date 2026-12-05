// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #12147 layer 15 — which published class answers a «Шукаю» request (D52-X63q).
public sealed class SeekMatchingTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Teacher = Guid.NewGuid();
    private static readonly Guid Space = Guid.NewGuid();

    private static SessionInterestRequest Request(
        Guid? teacher = null, Guid? space = null, string? discipline = "Yin", SessionFormat format = SessionFormat.Group,
        string? city = "kyiv", string? district = null, PartsOfDay parts = PartsOfDay.Evening, TimeOnly? time = null) =>
        SessionInterestRequest.Seek(
            PlatformActorId.New(),
            teacher is { } t ? new PlatformActorId(t) : null,
            new SeekWhen(SeekDays.Tuesday, time is null ? parts : PartsOfDay.None, time),
            format,
            note: null,
            space is { } s ? new TenantId(s) : null,
            Now,
            discipline,
            city is null ? null : new SeekPlace(city, district));

    private static OfferedClass Class(
        string? discipline = "Yin", SessionFormat format = SessionFormat.Group, string? city = "kyiv",
        DayOfWeek day = DayOfWeek.Tuesday, PartsOfDay part = PartsOfDay.Evening) =>
        new(Teacher, Space, discipline, format, city, day, part);

    [Fact]
    public void ARequestToEveryone_TakesAnyTeacherAndSpace() =>
        Assert.True(SeekMatching.Matches(Request(), Class()));

    [Fact]
    public void AnAddressedRequest_TakesOnlyItsTeacher_AndASpaceLinkOnlyItsSpace()
    {
        Assert.True(SeekMatching.Matches(Request(teacher: Teacher), Class()));
        Assert.False(SeekMatching.Matches(Request(teacher: Guid.NewGuid()), Class()));
        Assert.True(SeekMatching.Matches(Request(space: Space), Class()));
        Assert.False(SeekMatching.Matches(Request(space: Guid.NewGuid()), Class()));
    }

    [Theory]
    [InlineData("Hatha", SessionFormat.Group, "kyiv", DayOfWeek.Tuesday, PartsOfDay.Evening)]
    [InlineData("Yin", SessionFormat.Individual, "kyiv", DayOfWeek.Tuesday, PartsOfDay.Evening)]
    [InlineData("Yin", SessionFormat.Group, "lviv", DayOfWeek.Tuesday, PartsOfDay.Evening)]
    [InlineData("Yin", SessionFormat.Group, "kyiv", DayOfWeek.Wednesday, PartsOfDay.Evening)]
    [InlineData("Yin", SessionFormat.Group, "kyiv", DayOfWeek.Tuesday, PartsOfDay.Morning)]
    public void OneDifference_IsNoMatch(string discipline, SessionFormat format, string city, DayOfWeek day, PartsOfDay part) =>
        Assert.False(SeekMatching.Matches(Request(), Class(discipline, format, city, day, part)));

    [Fact]
    public void WhatTheRequestDidNotName_IsNotCompared_AndTheDistrictNever()
    {
        Assert.True(SeekMatching.Matches(Request(discipline: null), Class("Hatha")));
        Assert.True(SeekMatching.Matches(Request(city: null), Class(city: "lviv")));
        Assert.True(SeekMatching.Matches(Request(district: "podil"), Class()));
    }

    [Fact]
    public void Online_MatchesOnlyOnline()
    {
        Assert.True(SeekMatching.Matches(Request(format: SessionFormat.Online, city: null), Class(format: SessionFormat.Online, city: null)));
        Assert.False(SeekMatching.Matches(Request(format: SessionFormat.Online, city: null), Class()));
        Assert.False(SeekMatching.Matches(Request(), Class(format: SessionFormat.Online, city: null)));
    }

    [Fact]
    public void ATimeStandsForItsPartOfTheDay() =>
        Assert.True(SeekMatching.Matches(Request(time: new TimeOnly(19, 0)), Class()));

    [Fact]
    public void AClosedOrDatedRequest_IsNeverMatched()
    {
        var withdrawn = Request();
        withdrawn.Withdraw(Now);
        var starts = Now.AddDays(1);
        var dated = SessionInterestRequest.Request(
            PlatformActorId.New(), new PlatformActorId(Teacher), new RequestedWindow(starts),
            new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionFormat.Group, null, null, Now, "Yin");

        Assert.False(SeekMatching.Matches(withdrawn, Class()));
        Assert.False(SeekMatching.Matches(dated, Class()));
    }
}
