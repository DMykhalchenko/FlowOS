using Microsoft.AspNetCore.Components.Web;
using System.Globalization;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #3421 — the quiet-hours rows rendered «10:00 PM» in a product that is 24-hour everywhere, because a
// native <input type="time"> takes its 12h/24h form from the BROWSER's UI locale, which the application
// cannot set (verified live in #3301 against uk-UA, uk, en-GB, de — none of them changed it).
//
// FlowTimeField exists so the cell TEXT is ours. #6827 replaced its pair of native <select>s with an hour
// grid → minute grid sheet; these tests assert the properties that carry the 24h guarantee, the two
// data-loss shapes the spec calls out, and the new three-tap path, rather than that the component renders.
public sealed class FlowTimeFieldTests : FlowOSTestContext
{
    private const string Id = "tf";

    private IRenderedComponent<FlowTimeField> RenderField(
        string? value, Action<string?>? onChanged = null, int minuteStep = 1, bool disabled = false)
        => Render<FlowTimeField>(p =>
        {
            p.Add(x => x.Name, Id)
             .Add(x => x.Value, value)
             .Add(x => x.MinuteStep, minuteStep)
             .Add(x => x.Disabled, disabled);
            if (onChanged is not null) p.Add(x => x.ValueChanged, v => onChanged(v));
        });

    [Fact]
    public void HourGrid_IsTwentyFour_ZeroPadded_WithNoAmPmAnywhere()
    {
        var cut = RenderField("22:00");
        cut.Find($"#{Id}").Click();

        var hours = TimeFieldTestHelper.Cells(cut, Id).Select(c => c.TextContent).ToList();

        Assert.Equal(24, hours.Count);
        Assert.Equal("00", hours[0]);
        Assert.Equal("23", hours[^1]);
        // The whole point: no meridiem marker can appear, in any casing.
        Assert.DoesNotContain("PM", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AM", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(cut.FindAll("input[type=time]"));
        Assert.Empty(cut.FindAll("select"));
    }

    // The defect's own mechanism, turned into an assertion: whatever the ambient culture, the rendered
    // cells are identical. An en-US host is where a native input would render 12-hour.
    [Theory]
    [InlineData("en-US")]
    [InlineData("uk-UA")]
    [InlineData("de-DE")]
    public void CellText_IsIdenticalUnderEveryCulture(string culture)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var cut = RenderField("22:00");
            cut.Find($"#{Id}").Click();

            var hours = TimeFieldTestHelper.Cells(cut, Id).Select(c => c.TextContent);

            Assert.Equal(Enumerable.Range(0, 24).Select(h => h.ToString("00")), hours);
            Assert.Equal("22:00", cut.Find($"#{Id}").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void EmptyValue_ShowsADash_NotMidnight()
    {
        var cut = RenderField(null);

        // "not set" must stay distinguishable from 00:00 — otherwise the field silently asserts midnight.
        Assert.Equal("—:—", cut.Find($"#{Id}").TextContent.Trim());
        Assert.Contains("ftf-empty", cut.Find(".ftf").ClassList);
    }

    [Fact]
    public void HalfEnteredTime_EmitsNothing()
    {
        string? emitted = "untouched";
        var cut = RenderField(null, v => emitted = v);

        TimeFieldTestHelper.PickHour(cut, Id, "22");

        // Only the hour is set. Emitting here would save a time the person has not finished choosing.
        Assert.Equal("untouched", emitted);
        Assert.Equal("22:—", cut.Find($"#{Id}").TextContent.Trim());
    }

    // The three-tap path the redesign exists for: open, hour, minute — and the minute pick commits.
    [Fact]
    public void OpenHourMinute_EmitsTwentyFourHourValue_AndClosesTheSheet()
    {
        string? emitted = null;
        var cut = RenderField(null, v => emitted = v, minuteStep: 5);

        TimeFieldTestHelper.PickTime(cut, Id, "22", "30");

        Assert.Equal("22:30", emitted);
        // §4d: a committed minute closes the sheet — there is no grid left to pick from.
        Assert.Empty(TimeFieldTestHelper.Cells(cut, Id));
        Assert.Equal("22:30", cut.Find($"#{Id}").TextContent.Trim());
    }

    [Fact]
    public void PickingAnHour_AdvancesToTheMinuteGrid()
    {
        var cut = RenderField(null, minuteStep: 5);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Cell(cut, Id, "09").Click();

        var minutes = TimeFieldTestHelper.Cells(cut, Id).Select(c => c.TextContent).ToList();
        Assert.Equal(12, minutes.Count);
        Assert.Equal("00", minutes[0]);
        Assert.Equal("55", minutes[^1]);
    }

    // Changing only the hour of a complete time must emit at once with the minute kept — a person fixing
    // 22:30 → 21:30 should not have to re-pick the minute for the value to save.
    [Fact]
    public void ChangingTheHourOfACompleteTime_KeepsTheMinute_AndEmits()
    {
        string? emitted = null;
        var cut = RenderField("22:30", v => emitted = v, minuteStep: 5);

        TimeFieldTestHelper.PickHour(cut, Id, "21");

        Assert.Equal("21:30", emitted);
    }

    // Rounding would edit a person's saved setting as a side effect of merely displaying it.
    [Fact]
    public void StoredMinuteOutOfStep_IsOffered_NotRounded()
    {
        var cut = RenderField("22:37", minuteStep: 5);

        cut.Find($"#{Id}").Click();
        cut.Find(".ftf-half:last-of-type").Click();

        var minutes = TimeFieldTestHelper.Cells(cut, Id).Select(c => c.TextContent).ToList();
        Assert.Contains("37", minutes);
        Assert.Contains("35", minutes);
        Assert.Equal("37", TimeFieldTestHelper.Cells(cut, Id)
            .Single(c => c.ClassList.Contains("ftf-cell--sel")).TextContent);
    }

    [Fact]
    public void MinuteStep_LimitsTheOfferedMinutes()
    {
        var cut = RenderField("22:00", minuteStep: 5);

        cut.Find($"#{Id}").Click();
        cut.Find(".ftf-half:last-of-type").Click();

        var minutes = TimeFieldTestHelper.Cells(cut, Id).Select(c => c.TextContent).ToList();
        Assert.Equal(12, minutes.Count);
        Assert.DoesNotContain("07", minutes);
    }

    // MinuteStep=1 cannot show 60 cells on a phone: the grid is the 5-minute cells and −1/+1 reach the rest.
    [Fact]
    public void MinuteStepOne_ShowsFiveMinuteCells_AndNudgesToTheExactMinute()
    {
        string? emitted = null;
        var cut = RenderField("09:00", v => emitted = v, minuteStep: 1);

        cut.Find($"#{Id}").Click();
        cut.Find(".ftf-half:last-of-type").Click();

        Assert.Equal(12, TimeFieldTestHelper.Cells(cut, Id).Count);
        cut.FindAll(".ftf-nudge")[1].Click();
        cut.FindAll(".ftf-nudge")[1].Click();

        Assert.Equal("09:02", emitted);
        // Under MinuteStep=1 a minute pick must NOT close the sheet — that would make −1/+1 unreachable.
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "flowosDialog.close");
    }

    [Fact]
    public void Nudge_IsClampedToTheHour()
    {
        string? emitted = null;
        var cut = RenderField("09:59", v => emitted = v, minuteStep: 1);

        cut.Find($"#{Id}").Click();
        cut.Find(".ftf-half:last-of-type").Click();
        cut.FindAll(".ftf-nudge")[1].Click();

        // 59 + 1 must not roll into the next hour or wrap to 00: that would edit the hour unasked.
        Assert.Null(emitted);
        Assert.Equal("09:59", cut.Find($"#{Id}").TextContent.Trim());
    }

    [Fact]
    public void Disabled_TriggerIsDisabled_AndDoesNotOpen()
    {
        var cut = RenderField("07:00", disabled: true);

        Assert.True(cut.Find($"#{Id}").HasAttribute("disabled"));
        Assert.Contains("ftf-dis", cut.Find(".ftf").ClassList);
    }

    [Fact]
    public void ArrowKeys_MoveFocusAcrossTheGrid()
    {
        var cut = RenderField("22:00");
        cut.Find($"#{Id}").Click();

        TimeFieldTestHelper.Cell(cut, Id, "22").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Contains(JSInterop.Invocations, i =>
            i.Identifier == "flowosDialog.focus" && ((string)i.Arguments[0]!).EndsWith("-h23"));
    }

    [Fact]
    public void GridCell_IsTheSingleTabStop_OnlyForTheSelectedHour()
    {
        var cut = RenderField("22:00");
        cut.Find($"#{Id}").Click();

        var stops = TimeFieldTestHelper.Cells(cut, Id).Where(c => c.GetAttribute("tabindex") == "0").ToList();

        Assert.Equal("22", Assert.Single(stops).TextContent);
    }
}
