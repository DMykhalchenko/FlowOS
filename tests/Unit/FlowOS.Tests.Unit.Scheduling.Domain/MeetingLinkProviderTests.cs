// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-232 item 2 — MeetingLink.Provider is derived from the validated link's host.
public sealed class MeetingLinkProviderTests
{
    [Theory]
    [InlineData("https://zoom.us/j/123456789", MeetingProvider.Zoom)]
    [InlineData("https://zoom.com/j/123", MeetingProvider.Zoom)]
    [InlineData("https://us02web.zoom.us/j/987", MeetingProvider.Zoom)]
    [InlineData("https://meet.google.com/abc-defg-hij", MeetingProvider.GoogleMeet)]
    [InlineData("https://teams.microsoft.com/l/meetup-join/xyz", MeetingProvider.Teams)]
    [InlineData("https://teams.live.com/meet/abc", MeetingProvider.Teams)]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", MeetingProvider.YouTube)]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", MeetingProvider.YouTube)]
    [InlineData("https://jitsi.my-studio.com.ua/room", MeetingProvider.Other)]
    public void Provider_IsDerivedFromHost(string url, MeetingProvider expected) =>
        Assert.Equal(expected, MeetingLink.Create(url).Provider);

    [Fact]
    public void LookalikeHost_IsOther()
    {
        // zoom.us is a label of the host but not its suffix — a browser sends this to evil.example, not Zoom.
        Assert.Equal(MeetingProvider.Other, MeetingLink.Create("https://zoom.us.evil.example/j/1").Provider);
    }

    [Fact]
    public void TrailingDotHost_IsNormalised()
    {
        Assert.Equal(MeetingProvider.Zoom, MeetingLink.Create("https://zoom.us./j/1").Provider);
    }

    [Fact]
    public void UpperCaseHost_IsNormalised()
    {
        Assert.Equal(MeetingProvider.GoogleMeet, MeetingLink.Create("https://MEET.GOOGLE.COM/abc-defg-hij").Provider);
    }

    [Fact]
    public void DefaultLink_HasNoProvider()
    {
        Assert.Equal(MeetingProvider.Other, default(MeetingLink).Provider);
    }
}
