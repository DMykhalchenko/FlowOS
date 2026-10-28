// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #8239 (board ActualPractitioners) — the one line of a person's card for their nearest class, read in the STUDIO's frame.
public sealed class PractitionerNextClassLineTests
{
    private sealed class FrozenClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // 2026-10-28 12:00 UTC is 14:00 in Kyiv (UTC+2 after the October clock change), a Wednesday.
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 12, 0, 0, TimeSpan.Zero);

    // The studio's zone is the default (Europe/Kyiv) when nothing configures one; the clock is frozen so «today» is the 28th.
    private static StudioTime Studio() => new(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new FrozenClock(Now));

    private static PractitionerClassDto Class(DateTimeOffset startUtc, string title = "Вечірня віньяса") =>
        new(Guid.NewGuid(), title, startUtc, startUtc.AddHours(1), "Простір Дихання", 12, 3);

    private static string Line(DateTimeOffset startUtc, string title = "Вечірня віньяса")
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        try { return PractitionerNextClassLine.Format(Class(startUtc, title), Studio(), "Сьогодні", "Завтра"); }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public void AClassToday_NamesTheDayAsToday_InTheStudiosClock()
    {
        // 17:00 UTC = 19:00 in Kyiv, the same studio day.
        Assert.Equal("сьогодні, 19:00 · Вечірня віньяса", Line(Now.AddHours(5)));
    }

    [Fact]
    public void AClassTomorrow_NamesTheDayAsTomorrow()
    {
        // 07:00 UTC next day = 09:00 in Kyiv.
        Assert.Equal("завтра, 09:00 · Вечірня віньяса", Line(new DateTimeOffset(2026, 10, 29, 7, 0, 0, TimeSpan.Zero)));
    }

    // The frame is the studio's, not the server's: 22:30 UTC on the 28th is 00:30 on the 29th in Kyiv — TOMORROW for the studio, though the same calendar day in UTC.
    [Fact]
    public void ADayIsReadInTheStudiosFrame_NotTheServers()
    {
        Assert.Equal("завтра, 00:30 · Вечірня віньяса", Line(new DateTimeOffset(2026, 10, 28, 22, 30, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void ALaterClass_NamesTheWeekdayAndTheDate()
    {
        var line = Line(new DateTimeOffset(2026, 11, 5, 7, 0, 0, TimeSpan.Zero));

        Assert.EndsWith(", 09:00 · Вечірня віньяса", line);
        Assert.Contains("5 листопада", line);
    }

    [Fact]
    public void AClassOfAnotherYear_NamesTheYear()
    {
        Assert.Contains("2027", Line(new DateTimeOffset(2027, 1, 7, 7, 0, 0, TimeSpan.Zero)));
    }
}
