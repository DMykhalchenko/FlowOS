using System.Globalization;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #3421 — the quiet-hours rows rendered «10:00 PM» in a product that is 24-hour everywhere, because a
// native <input type="time"> takes its 12h/24h form from the BROWSER's UI locale, which the application
// cannot set (verified live in #3301 against uk-UA, uk, en-GB, de — none of them changed it).
//
// FlowTimeField exists so the option TEXT is ours. These tests assert the properties that carry that
// guarantee, and the two data-loss shapes the spec calls out, rather than that the component renders.
public sealed class FlowTimeFieldTests : FlowOSTestContext
{
    [Fact]
    public void Hours_AreTwentyFour_ZeroPadded_WithNoAmPmAnywhere()
    {
        var cut = Render<FlowTimeField>(p => p.Add(x => x.Value, "22:00"));

        var hours = cut.FindAll("select")[0].QuerySelectorAll("option").Select(o => o.TextContent).ToList();

        Assert.Equal(24, hours.Count);
        Assert.Equal("00", hours[0]);
        Assert.Equal("23", hours[^1]);
        // The whole point: no meridiem marker can appear, in any casing.
        Assert.DoesNotContain("PM", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AM", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // The defect's own mechanism, turned into an assertion: whatever the ambient culture, the rendered
    // options are identical. An en-US host is where a native input would render 12-hour, so it is the
    // culture that matters here.
    [Theory]
    [InlineData("en-US")]
    [InlineData("uk-UA")]
    [InlineData("de-DE")]
    public void OptionText_IsIdenticalUnderEveryCulture(string culture)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var cut = Render<FlowTimeField>(p => p.Add(x => x.Value, "22:00"));

            var hours = cut.FindAll("select")[0].QuerySelectorAll("option").Select(o => o.TextContent);

            Assert.Equal(Enumerable.Range(0, 24).Select(h => h.ToString("00")), hours);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void EmptyValue_ShowsADash_NotMidnight()
    {
        var cut = Render<FlowTimeField>(p => p.Add(x => x.Value, null));

        // "not set" must stay distinguishable from 00:00 — otherwise the field silently asserts midnight.
        Assert.Contains("—", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("", cut.FindAll("select")[0].QuerySelector("option")!.GetAttribute("value"));
    }

    [Fact]
    public void HalfEnteredTime_EmitsNothing()
    {
        string? emitted = "untouched";
        var cut = Render<FlowTimeField>(p => p
            .Add(x => x.Value, null)
            .Add(x => x.ValueChanged, v => emitted = v));

        cut.FindAll("select")[0].Change("22");

        // Only the hour is set. Emitting here would save a time the person has not finished choosing.
        Assert.Equal("untouched", emitted);
    }

    [Fact]
    public void BothHalvesSet_EmitsTwentyFourHourValue()
    {
        string? emitted = null;
        var cut = Render<FlowTimeField>(p => p
            .Add(x => x.Value, null)
            .Add(x => x.ValueChanged, v => emitted = v));

        cut.FindAll("select")[0].Change("22");
        cut.FindAll("select")[1].Change("30");

        Assert.Equal("22:30", emitted);
    }

    // Rounding would edit a person's saved setting as a side effect of merely displaying it.
    [Fact]
    public void StoredMinuteOutOfStep_IsOffered_NotRounded()
    {
        var cut = Render<FlowTimeField>(p => p
            .Add(x => x.Value, "22:37")
            .Add(x => x.MinuteStep, 5));

        var minutes = cut.FindAll("select")[1].QuerySelectorAll("option").Select(o => o.TextContent).ToList();

        Assert.Contains("37", minutes);
        Assert.Contains("35", minutes);
        Assert.Equal("37", cut.FindAll("select")[1].QuerySelectorAll("option")
            .Single(o => o.HasAttribute("selected")).TextContent);
    }

    [Fact]
    public void MinuteStep_LimitsTheOfferedMinutes()
    {
        var cut = Render<FlowTimeField>(p => p
            .Add(x => x.Value, "22:00")
            .Add(x => x.MinuteStep, 5));

        var minutes = cut.FindAll("select")[1].QuerySelectorAll("option").Select(o => o.TextContent).ToList();

        Assert.Equal(12, minutes.Count);
        Assert.DoesNotContain("07", minutes);
    }
}
