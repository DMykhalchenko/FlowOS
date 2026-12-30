using FlowOS.Modules.Platform.Domain.SearchEngines;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #13859 — when an address already announced to the search engines is announced again.
public sealed class SearchAnnouncementTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ANewerContentTime_IsDue_OnlyADayAfterTheLastAnnouncement()
    {
        var announcement = SearchAnnouncement.Record("/guides", Now.AddDays(-3), Now);
        var modified = Now.AddHours(1);

        Assert.False(announcement.IsDue(modified, Now.AddHours(23)));
        Assert.True(announcement.IsDue(modified, Now.AddHours(24)));
    }

    [Fact]
    public void TheSameContentTime_IsNeverDue_WhateverItsFractionOfASecond()
    {
        var modified = Now.AddDays(-3).AddTicks(1234567);
        var announcement = SearchAnnouncement.Record("/guides", modified, Now);

        Assert.False(announcement.IsDue(modified, Now.AddDays(30)));
    }

    [Fact]
    public void AnAddressWithoutAContentTime_IsNotAnnouncedAgain()
    {
        var announcement = SearchAnnouncement.Record("/pricing", null, Now);

        Assert.False(announcement.IsDue(null, Now.AddDays(30)));
    }

    [Fact]
    public void AnAddressThatGainsAContentTime_IsDue()
    {
        var announcement = SearchAnnouncement.Record("/s/syntez/classes", null, Now);

        Assert.True(announcement.IsDue(Now.AddHours(2), Now.AddDays(1)));
    }

    [Fact]
    public void RecordingAgain_StartsTheDayAnew_AndSettlesTheChange()
    {
        var announcement = SearchAnnouncement.Record("/guides", Now.AddDays(-3), Now);
        var later = Now.AddDays(2);

        announcement.RecordAgain(later, later);

        Assert.Equal(later, announcement.AnnouncedAtUtc);
        Assert.False(announcement.IsDue(later, later.AddDays(5)));
        Assert.False(announcement.IsDue(later.AddHours(1), later.AddHours(2)));
    }
}
