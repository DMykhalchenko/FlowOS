// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #8146 — «Години для оренди» of the premises wizard: the model (presets and a custom week) and the picker that draws it.
public sealed class PremisesHoursChoiceTests : FlowOSTestContext
{
    [Fact]
    public void TheDailyPreset_IsEverySevenDays_From8To22()
    {
        var spans = PremisesHoursChoice.Daily.ToSpans();

        Assert.Equal(7, spans.Count);
        Assert.All(spans, s => Assert.Equal((8 * 60, 22 * 60), (s.FromMinutes, s.ToMinutes)));
        Assert.True(PremisesHoursChoice.Daily.IsValid);
    }

    [Fact]
    public void TheWeekdaysPreset_IsMondayToFriday_From9To21_AndTheWeekendIsNotOffered()
    {
        var spans = PremisesHoursChoice.Weekdays.ToSpans();

        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday], spans.Select(s => s.Day));
        Assert.All(spans, s => Assert.Equal((9 * 60, 21 * 60), (s.FromMinutes, s.ToMinutes)));
    }

    [Fact]
    public void TheSpansBecomeRentalHoursTheDomainReadsBack()
    {
        var hours = RentalHours.Of(PremisesHoursChoice.Weekdays.ToSpans().Select(s => (s.Day, s.FromMinutes, s.ToMinutes)));

        Assert.Equal((9 * 60, 21 * 60), hours.SpanOf(DayOfWeek.Wednesday));
        Assert.Null(hours.SpanOf(DayOfWeek.Sunday));
    }

    [Fact]
    public void CustomStartsFromTheSelectedPreset_SoLookingAtTheRowsLosesNothing()
    {
        var custom = PremisesHoursChoice.Weekdays.AsCustom();

        Assert.Equal(PremisesHoursPreset.Custom, custom.Preset);
        Assert.Equal(PremisesHoursChoice.Weekdays.ToSpans(), custom.ToSpans());
    }

    [Theory]
    [InlineData("10:00", "10:00", false)]   // ends when it starts
    [InlineData("12:00", "09:00", false)]   // would cross backwards (a window does not cross midnight)
    [InlineData("09:00", "09:30", true)]
    [InlineData("00:00", "23:30", true)]
    [InlineData("", "10:00", false)]
    [InlineData("09:00", "24:00", false)]   // the time field has no 24
    [InlineData("09:10", "12:00", false)]   // off the half-hour grid the domain asks for
    [InlineData("09:00", "12:15", false)]
    public void AnOpenDay_NeedsASpanThatEndsAfterItStarts(string from, string to, bool expected) =>
        Assert.Equal(expected, new PremisesDayHours(DayOfWeek.Monday, true, from, to).Valid);

    [Fact]
    public void AClosedDay_IsAlwaysValid_AndAWeekWithNoOpenDayIsNot()
    {
        Assert.True(new PremisesDayHours(DayOfWeek.Monday, false, "", "").Valid);

        var closed = PremisesHoursChoice.Daily with { Days = [.. PremisesHoursChoice.Daily.Days.Select(d => d with { Open = false })] };
        Assert.False(closed.IsValid);
        Assert.Empty(closed.ToSpans());
    }

    [Fact]
    public void ChangingADay_TurnsThePresetIntoCustom_AndTouchesOnlyThatDay()
    {
        var changed = PremisesHoursChoice.Daily.WithDay(DayOfWeek.Sunday, d => d with { Open = false });

        Assert.Equal(PremisesHoursPreset.Custom, changed.Preset);
        Assert.False(changed.Days.Single(d => d.Day == DayOfWeek.Sunday).Open);
        Assert.Equal(6, changed.Days.Count(d => d.Open));
    }

    private IRenderedComponent<PremisesHoursPicker> Render(PremisesHoursChoice choice, Action<PremisesHoursChoice> onChanged) =>
        Render<PremisesHoursPicker>(p => p
            .Add(x => x.Choice, choice)
            .Add(x => x.ChoiceChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create<PremisesHoursChoice>(this, onChanged)));

    [Fact]
    public void ThePicker_ShowsTheThreePresets_AndNoRowsUntilCustom()
    {
        var cut = Render(PremisesHoursChoice.Daily, _ => { });

        Assert.Equal(["Daily 8–22", "Weekdays 9–21", "Custom"], cut.FindAll(".seg-item").Select(i => i.TextContent.Trim()));
        Assert.Empty(cut.FindAll(".phk-day"));
    }

    [Fact]
    public void ChoosingAPreset_RaisesThatPreset()
    {
        PremisesHoursChoice? raised = null;
        var cut = Render(PremisesHoursChoice.Daily, c => raised = c);

        cut.FindAll(".seg-item")[1].Click();

        Assert.Equal(PremisesHoursPreset.Weekdays, raised?.Preset);
    }

    [Fact]
    public void Custom_ShowsSevenRowsInTheWeeksOrder_EachWithAnOpenKey()
    {
        var cut = Render(PremisesHoursChoice.Weekdays.AsCustom(), _ => { });

        var days = cut.FindAll(".phk-day");
        Assert.Equal(7, days.Count);
        Assert.StartsWith("Mon", days[0].QuerySelector(".phk-name")!.TextContent);
        Assert.StartsWith("Sun", days[6].QuerySelector(".phk-name")!.TextContent);
        Assert.Equal(5, cut.FindAll(".phk-open--on").Count);      // Mon–Fri open
        Assert.Equal(10, cut.FindComponents<FlowTimeField>().Count);   // a from–to only for the open days
    }

    [Fact]
    public void TheOpenKey_ClosesADay_AndSaysSoInItsName()
    {
        PremisesHoursChoice? raised = null;
        var cut = Render(PremisesHoursChoice.Daily.AsCustom(), c => raised = c);

        cut.FindAll(".phk-open")[6].Click();   // Sunday

        Assert.False(raised!.Days.Single(d => d.Day == DayOfWeek.Sunday).Open);
        Assert.Contains("open", cut.FindAll(".phk-open")[6].GetAttribute("aria-label"));
    }

    [Fact]
    public void ABrokenSpan_SaysSoUnderItsDay_AndAWeekWithNoOpenDaySaysThat()
    {
        var broken = PremisesHoursChoice.Daily.WithDay(DayOfWeek.Monday, d => d with { From = "12:00", To = "10:00" });
        var cut = Render(broken, _ => { });

        Assert.Single(cut.FindAll(".phk-err"));
        Assert.Contains("must be later", cut.Find(".phk-err").TextContent);

        var none = PremisesHoursChoice.Daily with { Preset = PremisesHoursPreset.Custom, Days = [.. PremisesHoursChoice.Daily.Days.Select(d => d with { Open = false })] };
        var noneCut = Render(none, _ => { });
        Assert.Contains("Open at least one day", noneCut.Find(".phk-err").TextContent);
    }

    [Fact]
    public void ChangingAFromTime_RaisesTheChangedWeek()
    {
        PremisesHoursChoice? raised = null;
        var cut = Render(PremisesHoursChoice.Daily.AsCustom(), c => raised = c);

        cut.InvokeAsync(() => cut.FindComponents<FlowTimeField>()[0].Instance.ValueChanged.InvokeAsync("07:30"));

        Assert.Equal("07:30", raised!.Days.Single(d => d.Day == DayOfWeek.Monday).From);
        Assert.Equal("22:00", raised.Days.Single(d => d.Day == DayOfWeek.Monday).To);
    }
}
