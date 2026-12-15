using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X99 (#9873 layer 5, boards PublicProfileNeu, DeskPublicList): the schedule of a teacher is the whole read grouped by day, under a strip of seven days that JUMPS to a day and hides nothing.
public sealed class PractitionerScheduleByDayTests : FlowOSTestContext
{
    public PractitionerScheduleByDayTests()
    {
        JSInterop.SetupModule($"./js/schedule-days.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private static PublicPractitionerSessionDto Class(int dayOffset, int hour, string title, long? price = 25000, string? studio = "Простір Дихання")
    {
        var day = StudioToday.AddDays(dayOffset);
        var noon = new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        var offset = StudioClock.ToDisplay(noon).Offset;
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), offset).ToUniversalTime();
        return new PublicPractitionerSessionDto(Guid.NewGuid(), studio is null ? null : "dyhannia", studio, title, start, start.AddHours(1), PriceKopecks: price);
    }

    private IRenderedComponent<PractitionerScheduleByDay> Render(params PublicPractitionerSessionDto[] sessions) =>
        Render<PractitionerScheduleByDay>(p => p.Add(x => x.Sessions, sessions).Add(x => x.ProfileSlug, "olena-koval").Add(x => x.Scope, "m"));

    [Fact]
    public void TheWholeRead_IsGroupedByDay_AndAClassBeyondTheStripIsStillThere()
    {
        var cut = Render(Class(0, 19, "Вечірня віньяса", 0), Class(1, 7, "Ранкова практика"), Class(1, 19, "Yin"), Class(30, 18, "Віньяса-флоу"));

        Assert.Equal(3, cut.FindAll(".sbd-head").Count);
        Assert.Equal(4, cut.FindAll(".sbd-row").Count);
        Assert.Equal(["Вечірня віньяса", "Ранкова практика", "Yin", "Віньяса-флоу"], cut.FindAll(".sbd-title").Select(t => t.TextContent).ToArray());
        Assert.Contains("Today", cut.FindAll(".sbd-head")[0].TextContent);
        Assert.Contains("Tomorrow", cut.FindAll(".sbd-head")[1].TextContent);
        Assert.Equal("Free", cut.Find(".sbd-price--free").TextContent.Trim());
    }

    [Fact]
    public void TheStrip_IsSevenDays_ADayWithNoClassIsDimmedAndNotPressable_AndNothingIsFiltered()
    {
        var cut = Render(Class(0, 19, "Вечірня віньяса"), Class(2, 19, "Yin"));

        var days = cut.FindAll(".sbd-day");
        Assert.Equal(7, days.Count);
        Assert.Equal([false, true, false, true, true, true, true], days.Select(d => d.HasAttribute("disabled")).ToArray());
        Assert.Contains("sbd-day--on", days[0].ClassList);
        Assert.Equal(2, cut.FindAll(".sbd-row").Count);
    }

    [Fact]
    public void TheMarkedDay_IsTheFirstOneWithAClass_NotADimmedToday()
    {
        var cut = Render(Class(2, 19, "Yin"));

        Assert.Equal([2], cut.FindAll(".sbd-day").Select((d, i) => (d, i)).Where(x => x.d.ClassList.Contains("sbd-day--on")).Select(x => x.i).ToArray());
    }

    [Fact]
    public async Task PressingADay_JumpsToItsHeader_MarksItCurrent_AndHidesNothing()
    {
        var cut = Render(Class(0, 19, "Вечірня віньяса"), Class(2, 19, "Yin"));
        var target = StudioToday.AddDays(2);

        await cut.Find($".sbd-day[data-day='{target:yyyy-MM-dd}']").ClickAsync(new MouseEventArgs());

        Assert.Equal($"sbd-m-{target:yyyyMMdd}", Assert.Single(JSInterop.Invocations, i => i.Identifier == "jump").Arguments[0]);
        Assert.Contains("sbd-day--on", cut.Find($".sbd-day[data-day='{target:yyyy-MM-dd}']").ClassList);
        Assert.Equal("true", cut.Find($".sbd-day[data-day='{target:yyyy-MM-dd}']").GetAttribute("aria-current"));
        Assert.Equal(2, cut.FindAll(".sbd-row").Count);
        Assert.NotNull(cut.Find($"#sbd-m-{target:yyyyMMdd}"));
    }

    [Fact]
    public void ARow_LeadsToItsBooking_ACardWithNoStudioSaysSo_AndTheRowMarkSitsAfterThePlace()
    {
        var cut = Render<PractitionerScheduleByDay>(p => p
            .Add(x => x.Sessions, [Class(0, 19, "Мандала", 30000, studio: null)])
            .Add(x => x.ProfileSlug, "olena-koval")
            .Add(x => x.RowMark, s => b => b.AddMarkupContent(0, "<span class=\"mark\">trial</span>")));

        var row = cut.Find(".sbd-row");
        Assert.StartsWith("/events/", row.GetAttribute("href"));
        Assert.Equal("No studio", cut.Find(".sbd-where").TextContent.Trim());
        Assert.Equal("trial", cut.Find(".sbd-what .mark").TextContent);
    }
}
