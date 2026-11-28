using Microsoft.AspNetCore.Components.Web;
using System.Globalization;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #3421 — the quiet-hours rows rendered «10:00 PM» in a product that is 24-hour everywhere, because a native <input type="time"> takes its 12h/24h form from the
// BROWSER's UI locale, which the application cannot set (verified live in #3301 against uk-UA, uk, en-GB, de — none of them changed it).
//
// FlowTimeField exists so the chip TEXT is ours. D47-P3 (#10828, layer 3d-1) made it the 15-minute chips of the boards TimePhone / DateTimeDesk: a sheet below 1024 px
// («Скасувати · Час · Готово», a draft), a popover under the field from 1024 px (typing wins). These tests assert the properties that carry the 24h guarantee, the draft,
// the typed entry and the step, rather than that the component renders.
public sealed class FlowTimeFieldTests : FlowOSTestContext
{
    private const string Id = "tf";

    private IRenderedComponent<FlowTimeField> RenderField(
        string? value, Action<string?>? onChanged = null, int minuteStep = 1, bool disabled = false, bool wide = false,
        IReadOnlyList<TimeBusyDay>? busy = null, int duration = 0, int eveningFrom = FlowTimeEntry.DefaultEveningFromMinutes,
        Action<BunitJSModuleInterop>? configureModule = null)
    {
        var module = JSInterop.SetupModule($"./js/option-popover.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("isWide").SetResult(wide);
        configureModule?.Invoke(module);
        return Render<FlowTimeField>(p =>
        {
            p.Add(x => x.Name, Id)
             .Add(x => x.Value, value)
             .Add(x => x.MinuteStep, minuteStep)
             .Add(x => x.Disabled, disabled)
             .Add(x => x.Busy, busy)
             .Add(x => x.EveningFromMinutes, eveningFrom)
             .Add(x => x.DurationMinutes, duration);
            if (onChanged is not null) p.Add(x => x.ValueChanged, v => onChanged(v));
        });
    }

    private static IReadOnlyList<string> ChipsUnder(IRenderedComponent<FlowTimeField> cut, int tab)
    {
        cut.FindAll(".ftf-period")[tab].Click();
        return TimeFieldTestHelper.Chips(cut, Id).Select(c => c.TextContent).ToList();
    }

    [Fact]
    public void TheChips_AreTheQuarterHours_ZeroPadded_WithNoAmPmAnywhere()
    {
        var cut = RenderField("22:00");
        cut.Find($"#{Id}").Click();

        var morning = ChipsUnder(cut, 0);
        var day = ChipsUnder(cut, 1);
        var evening = ChipsUnder(cut, 2);

        Assert.Equal(48, morning.Count);
        Assert.Equal("00:00", morning[0]);
        Assert.Equal("11:45", morning[^1]);
        Assert.Equal(20, day.Count);
        Assert.Equal("12:00", day[0]);
        Assert.Equal(28, evening.Count);
        Assert.Equal("17:00", evening[0]);
        Assert.Equal("23:45", evening[^1]);
        // The whole point: no meridiem marker can appear, in any casing.
        Assert.DoesNotContain("PM", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AM", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(cut.FindAll("input[type=time]"));
        Assert.Empty(cut.FindAll("select"));
    }

    // The defect's own mechanism, turned into an assertion: whatever the ambient culture, the rendered chips are identical. An en-US host is where a native input would
    // render 12-hour.
    [Theory]
    [InlineData("en-US")]
    [InlineData("uk-UA")]
    [InlineData("de-DE")]
    public void ChipText_IsIdenticalUnderEveryCulture(string culture)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var cut = RenderField("22:00");
            cut.Find($"#{Id}").Click();

            var evening = TimeFieldTestHelper.Chips(cut, Id).Select(c => c.TextContent);

            Assert.Equal(Enumerable.Range(17, 7).SelectMany(h => new[] { "00", "15", "30", "45" }.Select(m => $"{h:00}:{m}")), evening);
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
    public void TheSheetOpensOnThePartOfTheDayOfTheValue_WithItsChipChosen()
    {
        var cut = RenderField("19:00");

        cut.Find($"#{Id}").Click();

        Assert.Equal("true", cut.FindAll(".ftf-period")[2].GetAttribute("aria-pressed"));
        Assert.Equal("false", cut.FindAll(".ftf-period")[0].GetAttribute("aria-pressed"));
        var chosen = Assert.Single(TimeFieldTestHelper.Chips(cut, Id), c => c.ClassList.Contains("ftf-chip--sel"));
        Assert.Equal("19:00", chosen.TextContent);
        Assert.Equal("true", chosen.GetAttribute("aria-pressed"));
    }

    // A chip is a DRAFT: «Готово» applies it, nothing else does.
    [Fact]
    public void AChip_IsADraft_UntilDone()
    {
        string? emitted = "untouched";
        var cut = RenderField("08:00", v => emitted = v);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Chip(cut, Id, "08:30").Click();

        Assert.Equal("untouched", emitted);
        Assert.Equal("08:00", cut.Find($"#{Id}").TextContent.Trim());

        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("08:30", emitted);
        Assert.Equal("08:30", cut.Find($"#{Id}").TextContent.Trim());
        // §4d: «Готово» closes the sheet — there is nothing left to pick from.
        Assert.Empty(TimeFieldTestHelper.Chips(cut, Id));
    }

    [Fact]
    public void Cancel_LeavesTheValueAsItWas()
    {
        string? emitted = "untouched";
        var cut = RenderField("08:00", v => emitted = v);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Chip(cut, Id, "08:30").Click();
        cut.Find(".ftf-bar .flow-btn-link").Click();

        Assert.Equal("untouched", emitted);
        Assert.Equal("08:00", cut.Find($"#{Id}").TextContent.Trim());
        Assert.Empty(TimeFieldTestHelper.Chips(cut, Id));
    }

    [Fact]
    public void DoneWithNothingChosen_EmitsNothing_AndCloses()
    {
        string? emitted = "untouched";
        var cut = RenderField(null, v => emitted = v);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("untouched", emitted);
        Assert.Equal("—:—", cut.Find($"#{Id}").TextContent.Trim());
        Assert.Empty(TimeFieldTestHelper.Chips(cut, Id));
    }

    [Fact]
    public void OpenTabChipDone_EmitsTwentyFourHourValue()
    {
        string? emitted = null;
        var cut = RenderField(null, v => emitted = v, minuteStep: 5);

        TimeFieldTestHelper.PickTime(cut, Id, "22", "30");

        Assert.Equal("22:30", emitted);
        Assert.Equal("22:30", cut.Find($"#{Id}").TextContent.Trim());
    }

    [Theory]
    [InlineData(1, 96)]
    [InlineData(5, 96)]
    [InlineData(15, 96)]
    [InlineData(30, 48)]
    [InlineData(60, 24)]
    public void MinuteStep_LimitsTheChips(int step, int expectedTotal)
    {
        var cut = RenderField("22:00", minuteStep: step);
        cut.Find($"#{Id}").Click();

        var total = ChipsUnder(cut, 0).Count + ChipsUnder(cut, 1).Count + ChipsUnder(cut, 2).Count;

        Assert.Equal(expectedTotal, total);
    }

    // Rounding would edit a person's saved setting as a side effect of merely displaying it.
    [Fact]
    public void StoredTimeOutOfStep_IsOffered_NotRounded()
    {
        var cut = RenderField("22:37", minuteStep: 5);

        cut.Find($"#{Id}").Click();

        var chips = TimeFieldTestHelper.Chips(cut, Id).Select(c => c.TextContent).ToList();
        Assert.Contains("22:37", chips);
        Assert.Contains("22:30", chips);
        Assert.Equal("22:37", Assert.Single(TimeFieldTestHelper.Chips(cut, Id), c => c.ClassList.Contains("ftf-chip--sel")).TextContent);
    }

    // «Ввести інший час»: a time between the chips is typed, digits first (1907 → 19:07).
    [Fact]
    public void ATypedTime_BetweenTheChips_IsAcceptedUnderAOneMinuteStep()
    {
        string? emitted = null;
        var cut = RenderField(null, v => emitted = v, minuteStep: 1);

        cut.Find($"#{Id}").Click();
        cut.Find(".ftf-other-open").Click();
        cut.Find(".ftf-sheet-input").Input("1907");
        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("19:07", emitted);
        Assert.Empty(TimeFieldTestHelper.Chips(cut, Id));
    }

    // What is typed last wins over a chip chosen before it.
    [Fact]
    public void ATypedTime_WinsOverAChosenChip()
    {
        string? emitted = null;
        var cut = RenderField(null, v => emitted = v, minuteStep: 5);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Choose(cut, Id, "17:00");
        cut.Find(".ftf-other-open").Click();
        cut.Find(".ftf-sheet-input").Input("1830");
        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("18:30", emitted);
    }

    [Theory]
    [InlineData("7pm", 1, "Enter a time like 19:00.")]
    [InlineData("2460", 1, "Enter a time like 19:00.")]
    [InlineData("0715", 30, "Pick a time in steps of 30 minutes.")]
    public void ATypedTimeThatIsNotOne_StaysOnScreenWithItsReason_AndEmitsNothing(string typed, int step, string reason)
    {
        string? emitted = "untouched";
        var cut = RenderField(null, v => emitted = v, minuteStep: step);

        cut.Find($"#{Id}").Click();
        cut.Find(".ftf-other-open").Click();
        cut.Find(".ftf-sheet-input").Input(typed);
        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("untouched", emitted);
        Assert.Equal(reason, cut.Find(".ftf-err").TextContent.Trim());
        Assert.Equal("true", cut.Find(".ftf-sheet-input").GetAttribute("aria-invalid"));
        // The sheet stayed open: the person fixes the time rather than losing it.
        Assert.NotNull(cut.Find(".ftf-done"));
    }

    [Fact]
    public void Disabled_TriggerIsDisabled_AndDoesNotOpen()
    {
        var cut = RenderField("07:00", disabled: true);

        Assert.True(cut.Find($"#{Id}").HasAttribute("disabled"));
        Assert.Contains("ftf-dis", cut.Find(".ftf").ClassList);
    }

    [Fact]
    public void ArrowKeys_MoveFocusAcrossTheChips()
    {
        var cut = RenderField("22:00");
        cut.Find($"#{Id}").Click();

        TimeFieldTestHelper.Chip(cut, Id, "22:00").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        // 22:00 is the 21st chip of the evening (index 20); the arrow lands on index 21.
        Assert.Contains(JSInterop.Invocations, i =>
            i.Identifier == "flowosDialog.focus" && ((string)i.Arguments[0]!).EndsWith("-c21"));
    }

    [Fact]
    public void TheChosenChip_IsTheSingleTabStop()
    {
        var cut = RenderField("22:00");
        cut.Find($"#{Id}").Click();

        var stops = TimeFieldTestHelper.Chips(cut, Id).Where(c => c.GetAttribute("tabindex") == "0").ToList();

        Assert.Equal("22:00", Assert.Single(stops).TextContent);
    }

    // From 1024 px the same trigger opens a popover under the field, not the sheet (D52-D1: a window never opens a window; the field sits in a right-hand panel there).
    [Fact]
    public void Wide_TheFieldOpensAPopoverUnderTheField_WithNoSheet()
    {
        var cut = RenderField("19:00", wide: true);

        cut.Find($"#{Id}").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Empty(cut.FindAll(".ftf-chip"));
        Assert.Equal(96, cut.FindAll(".ftf-pop-opt").Count);
        Assert.Equal("combobox", cut.Find(".ftf-pop-input").GetAttribute("role"));
        var selected = Assert.Single(cut.FindAll(".ftf-pop-opt"), o => o.GetAttribute("aria-selected") == "true");
        Assert.Equal("19:00", selected.TextContent.Trim());
    }

    [Fact]
    public void Wide_PickingARowEmitsAtOnce_AndClosesThePopover()
    {
        string? emitted = null;
        var cut = RenderField("19:00", v => emitted = v, wide: true);

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        cut.FindAll(".ftf-pop-opt").First(o => o.TextContent.Trim() == "19:30").Click();

        Assert.Equal("19:30", emitted);
        Assert.Empty(cut.FindAll(".ftf-pop"));
    }

    // Typing IS the filter, and typing wins: 193 narrows the list to 19:30, Enter takes it.
    [Fact]
    public void Wide_TypingNarrowsTheList_AndEnterTakesTheFirstRow()
    {
        string? emitted = null;
        var cut = RenderField("19:00", v => emitted = v, wide: true);

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        cut.Find(".ftf-pop-input").Input("193");

        Assert.Equal(["19:30"], cut.FindAll(".ftf-pop-opt").Select(o => o.TextContent.Trim()).ToArray());

        cut.Find(".ftf-pop-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("19:30", emitted);
    }

    // With no row left the typed digits are parsed: a minute between the chips under a one-minute step.
    [Fact]
    public void Wide_ATypedTimeBetweenTheChips_IsTakenOnEnter()
    {
        string? emitted = null;
        var cut = RenderField(null, v => emitted = v, minuteStep: 1, wide: true);

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        cut.Find(".ftf-pop-input").Input("1907");
        cut.Find(".ftf-pop-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("19:07", emitted);
    }

    [Fact]
    public void Wide_ATypedTimeThatIsNotOne_StaysOpenWithItsReason()
    {
        string? emitted = "untouched";
        var cut = RenderField(null, v => emitted = v, minuteStep: 1, wide: true);

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        cut.Find(".ftf-pop-input").Input("99");
        cut.Find(".ftf-pop-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("untouched", emitted);
        Assert.Equal("Enter a time like 19:00.", cut.Find(".ftf-err").TextContent.Trim());
        Assert.NotNull(cut.Find(".ftf-pop"));
    }

    // ── What is taken (D47-P3, layer 3d-3; the board TimePhone): 18:00–18:45 is held by a class of the studio. ──

    private static readonly IReadOnlyList<TimeBusyDay> Taken = [new TimeBusyDay(null, [new TimeBusySpan(18 * 60, 18 * 60 + 45, "Pilates для спини")])];

    private static string StateOfChip(AngleSharp.Dom.IElement chip) =>
        chip.ClassList.Contains("ftf-chip--busy") ? "busy" : chip.ClassList.Contains("ftf-chip--cross") ? "cross" : "free";

    [Fact]
    public void ATakenChip_IsStruckThroughAndDisabled_AToneIsAChipThatWouldRunIntoIt_AndTheRestAreFree()
    {
        var cut = RenderField("19:00", busy: Taken, duration: 60);
        cut.Find($"#{Id}").Click();

        var states = TimeFieldTestHelper.Chips(cut, Id).ToDictionary(c => c.TextContent, StateOfChip);

        Assert.Equal("free", states["17:00"]);
        Assert.Equal("cross", states["17:15"]);
        Assert.Equal("cross", states["17:45"]);
        Assert.Equal("busy", states["18:00"]);
        Assert.Equal("busy", states["18:30"]);
        Assert.Equal("free", states["18:45"]);
        Assert.Equal("free", states["19:00"]);
        Assert.Equal("true", TimeFieldTestHelper.Chip(cut, Id, "18:15").GetAttribute("aria-disabled"));
        Assert.Null(TimeFieldTestHelper.Chip(cut, Id, "17:15").GetAttribute("aria-disabled"));
        Assert.Equal("The hall is taken at this time (18:00–18:45). · Pilates для спини", TimeFieldTestHelper.Chip(cut, Id, "18:15").GetAttribute("title"));
    }

    // Control: with nothing taken, no chip is marked and no legend is drawn — the field is what it was.
    [Fact]
    public void NothingTaken_NoChipIsMarked_AndThereIsNoLegend()
    {
        var cut = RenderField("19:00");
        cut.Find($"#{Id}").Click();

        Assert.All(TimeFieldTestHelper.Chips(cut, Id), c => Assert.Equal("free", StateOfChip(c)));
        Assert.Empty(cut.FindAll(".ftf-legend"));
        Assert.Empty(cut.FindAll(".ftf-note"));
    }

    [Fact]
    public void TheLegend_IsDrawnOnlyWhenSomethingIsTaken()
    {
        var cut = RenderField("19:00", busy: Taken, duration: 60);

        cut.Find($"#{Id}").Click();

        Assert.Contains("Struck through", cut.Find(".ftf-legend").TextContent);
    }

    [Fact]
    public void PressingATakenChip_ChangesNothing()
    {
        string? emitted = "untouched";
        var cut = RenderField("19:00", v => emitted = v, busy: Taken, duration: 60);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Chip(cut, Id, "18:15").Click();
        Assert.Equal("The hall is taken at this time (18:00–18:45). · Pilates для спини", cut.Find(".ftf-err").TextContent.Trim());
        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("untouched", emitted);
        Assert.Equal("19:00", cut.Find($"#{Id}").TextContent.Trim());
    }

    // A toned chip is still an answer — the person is told into what it runs, and may keep it.
    [Fact]
    public void AToneChip_StaysPressable_AndSaysIntoWhatItRuns()
    {
        string? emitted = null;
        var cut = RenderField("19:00", v => emitted = v, busy: Taken, duration: 60);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Choose(cut, Id, "17:30");

        Assert.Equal("Runs into the next class at 18:00 · Pilates для спини", cut.Find(".ftf-note").TextContent.Trim());

        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("17:30", emitted);
    }

    [Fact]
    public void ATypedTime_InATakenStretch_IsRefusedWithTheStretchNamed_AndEmitsNothing()
    {
        string? emitted = "untouched";
        var cut = RenderField(null, v => emitted = v, minuteStep: 5, busy: Taken, duration: 60);

        cut.Find($"#{Id}").Click();
        cut.Find(".ftf-other-open").Click();
        cut.Find(".ftf-sheet-input").Input("1815");
        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("untouched", emitted);
        Assert.Equal("The hall is taken at this time (18:00–18:45). · Pilates для спини", cut.Find(".ftf-err").TextContent.Trim());
        Assert.NotNull(cut.Find(".ftf-done"));
    }

    // The end of a stretch is free: a class may begin when the last one ends.
    [Fact]
    public void ATypedTime_AtTheEndOfAStretch_IsAccepted()
    {
        string? emitted = null;
        var cut = RenderField(null, v => emitted = v, minuteStep: 5, busy: Taken, duration: 45);

        cut.Find($"#{Id}").Click();
        cut.Find(".ftf-other-open").Click();
        cut.Find(".ftf-sheet-input").Input("1845");
        TimeFieldTestHelper.Done(cut, Id);

        Assert.Equal("18:45", emitted);
    }

    // The single tab stop must be a chip that can be pressed: a taken first chip cannot hold the focus.
    [Fact]
    public void WhenTheFirstChipsAreTaken_TheTabStopIsTheFirstFreeOne()
    {
        var cut = RenderField(null, busy: [new TimeBusyDay(null, [new TimeBusySpan(0, 60)])]);

        cut.Find($"#{Id}").Click();

        var stop = Assert.Single(TimeFieldTestHelper.Chips(cut, Id), c => c.GetAttribute("tabindex") == "0");
        Assert.Equal("01:00", stop.TextContent);
    }

    [Fact]
    public void Wide_ATakenRowIsStruckThroughWithItsWord_AToneRowSaysOverlap()
    {
        var cut = RenderField("19:00", wide: true, busy: Taken, duration: 60);

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));

        var taken = cut.FindAll(".ftf-pop-opt").Single(o => o.TextContent.Trim().StartsWith("18:15", StringComparison.Ordinal));
        Assert.Contains("ftf-pop-opt--busy", taken.ClassList);
        Assert.Equal("true", taken.GetAttribute("aria-disabled"));
        Assert.Contains("taken", taken.TextContent);
        var toned = cut.FindAll(".ftf-pop-opt").Single(o => o.TextContent.Trim().StartsWith("17:30", StringComparison.Ordinal));
        Assert.Contains("ftf-pop-opt--cross", toned.ClassList);
        Assert.Contains("overlap", toned.TextContent);
        var free = cut.FindAll(".ftf-pop-opt").Single(o => o.TextContent.Trim().StartsWith("19:30", StringComparison.Ordinal));
        Assert.DoesNotContain("ftf-pop-opt--busy", free.ClassList);
        Assert.DoesNotContain("ftf-pop-opt--cross", free.ClassList);
    }

    [Fact]
    public void Wide_PressingATakenRow_KeepsThePopoverOpen_WithTheReason_AndEmitsNothing()
    {
        string? emitted = "untouched";
        var cut = RenderField("19:00", v => emitted = v, wide: true, busy: Taken, duration: 60);

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        cut.FindAll(".ftf-pop-opt").Single(o => o.TextContent.Trim().StartsWith("18:15", StringComparison.Ordinal)).Click();

        Assert.Equal("untouched", emitted);
        Assert.NotNull(cut.Find(".ftf-pop"));
        Assert.Equal("The hall is taken at this time (18:00–18:45). · Pilates для спини", cut.Find(".ftf-err").TextContent.Trim());
    }

    [Fact]
    public void Wide_ATypedTimeInATakenStretch_IsRefusedOnEnter()
    {
        string? emitted = "untouched";
        var cut = RenderField(null, v => emitted = v, minuteStep: 5, wide: true, busy: Taken, duration: 60);

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        cut.Find(".ftf-pop-input").Input("1815");
        cut.Find(".ftf-pop-input").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("untouched", emitted);
        Assert.Contains("18:00–18:45", cut.Find(".ftf-err").TextContent);
    }

    // #11585: a second render's pass reached «reveal» while the first still awaited «place» (which shows the panel), so the flag was spent on a row of a panel that was not
    // displayed and the list opened at 00:00. The pass must wait for «place» to finish, and then reveal.
    [Fact]
    public void Wide_TheCursorRowIsNotRevealed_UntilThePanelIsPlaced()
    {
        JSRuntimeInvocationHandler? place = null;
        BunitJSModuleInterop? js = null;
        var cut = RenderField("19:00", wide: true, configureModule: m =>
        {
            js = m;
            place = m.SetupVoid("place", _ => true);
        });

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        cut.Find(".ftf-pop-input").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.DoesNotContain(js!.Invocations, i => i.Identifier == "reveal");

        place!.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Contains(js.Invocations, i => i.Identifier == "reveal"));
    }

    [Fact]
    public void Wide_EscapeClosesThePopover_WithoutChangingTheValue()
    {
        string? emitted = "untouched";
        var cut = RenderField("19:00", v => emitted = v, wide: true);

        cut.Find($"#{Id}").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ftf-pop-opt")));
        cut.Find(".ftf-pop-input").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal("untouched", emitted);
        Assert.Empty(cut.FindAll(".ftf-pop"));
    }

    // ── D52-X42: a series — a chip is struck if it is taken on ANY chosen day, one line under the chips names the days ──

    private static readonly IReadOnlyList<TimeBusyDay> Series =
    [
        new TimeBusyDay("пт 16.10", [new TimeBusySpan(18 * 60, 18 * 60 + 45, "Pilates для спини")]),
        new TimeBusyDay("пт 23.10", []),
        new TimeBusyDay("пт 30.10", [new TimeBusySpan(18 * 60 + 30, 19 * 60 + 30, "Вечірня віньяса")]),
    ];

    [Fact]
    public void ASeries_StrikesAChipTakenOnAnyDay_AndFreesOneTakenOnNone()
    {
        var cut = RenderField("19:00", busy: Series, duration: 60);
        cut.Find($"#{Id}").Click();

        var states = TimeFieldTestHelper.Chips(cut, Id).ToDictionary(c => c.TextContent, StateOfChip);

        Assert.Equal("busy", states["18:00"]);
        Assert.Equal("busy", states["19:15"]);
        Assert.Equal("free", states["19:30"]);
        Assert.Equal("free", states["20:00"]);
    }

    [Fact]
    public void PressingAChip_TakenOnTwoOfThreeDays_SaysOnWhichDays_AndChangesNothing()
    {
        string? emitted = "untouched";
        var cut = RenderField("19:00", v => emitted = v, busy: Series, duration: 60);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Chip(cut, Id, "18:30").Click();

        Assert.Equal("untouched", emitted);
        Assert.Equal("Taken on 2 of 3 days: пт 16.10 — Pilates для спини; пт 30.10 — Вечірня віньяса", cut.Find(".ftf-err").TextContent.Trim());
    }

    [Fact]
    public void TheDaysLine_NamesThree_ThenAnEllipsis()
    {
        var days = Enumerable.Range(1, 5).Select(i => new TimeBusyDay($"d{i}", [new TimeBusySpan(18 * 60, 19 * 60, null)])).ToList();
        var cut = RenderField("19:00", busy: days, duration: 60);

        cut.Find($"#{Id}").Click();
        TimeFieldTestHelper.Chip(cut, Id, "18:00").Click();

        Assert.Equal("Taken on 5 of 5 days: d1; d2; d3; …", cut.Find(".ftf-err").TextContent.Trim());
    }

    // ── D52-X42: «Вечір» begins at the host's «Вечір з» ──

    [Fact]
    public void AHostsEveningFrom_MovesTheEveningTab()
    {
        var cut = RenderField("19:00", eveningFrom: 18 * 60);
        cut.Find($"#{Id}").Click();

        var evening = ChipsUnder(cut, 2);

        Assert.Equal("18:00", evening[0]);
        Assert.DoesNotContain("17:45", evening);
    }
}
