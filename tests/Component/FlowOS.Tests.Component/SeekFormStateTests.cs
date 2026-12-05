// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using Xunit;

namespace FlowOS.Tests.Component;

// #12147 layer 3 — the chips of the «Шукаю» form travel in the address (the sign-in return, the guest door's refusal), so what goes out must come back,
// and what the address cannot vouch for must be dropped rather than guessed.
public sealed class SeekFormStateTests
{
    [Fact]
    public void GeneralForm_NeedsACity_UnlessTheClassIsOnline()
    {
        var state = new SeekFormState(null, SessionFormat.Group, SeekDays.Monday, PartsOfDay.Morning, null);

        Assert.False(state.IsCompleteFor(SeekTargetKind.General));
        Assert.True(state.IsCompleteFor(SeekTargetKind.Space));
        Assert.True(state.PickCity("kyiv").IsCompleteFor(SeekTargetKind.General));
        Assert.True((state with { Format = SessionFormat.Online }).IsCompleteFor(SeekTargetKind.General));
    }

    [Fact]
    public void Query_RoundTripsEveryChip()
    {
        var state = new SeekFormState("Yin Yoga", SessionFormat.Group, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, SeekLevel.Beginner);

        var q = state.ToQuery().ToDictionary(kv => kv.Key, kv => kv.Value);
        var back = SeekFormState.FromQuery(q["what"], q["format"], q["days"], q["parts"], q["level"]);

        Assert.Equal(state, back);
    }

    [Fact]
    public void FromQuery_DropsWhatItCannotVouchFor()
    {
        var state = SeekFormState.FromQuery("  ", "Hall", "-3", "255", "Expert");

        Assert.Null(state.Discipline);
        Assert.Null(state.Format);
        Assert.Equal(SeekDays.None, state.Days);
        Assert.Equal(PartsOfDay.Morning | PartsOfDay.Day | PartsOfDay.Evening, state.Parts);
        Assert.Null(state.Level);
    }

    [Fact]
    public void FromQuery_KeepsOnlyTheBitsOfRealDays()
    {
        var state = SeekFormState.FromQuery(null, null, "130", null, null);

        Assert.Equal(SeekDays.Tuesday, state.Days);
    }

    [Fact]
    public void IsComplete_NeedsAFormatADayAndAPartOfTheDay()
    {
        var empty = SeekFormState.Empty;
        var withFormat = empty with { Format = SessionFormat.Online };
        var withDay = withFormat.ToggleDay(SeekDays.Monday);

        Assert.False(empty.IsComplete);
        Assert.False(withFormat.IsComplete);
        Assert.False(withDay.IsComplete);
        Assert.True(withDay.TogglePart(PartsOfDay.Morning).IsComplete);
    }

    [Fact]
    public void Toggles_TakeBackWhatASecondTapGave()
    {
        var state = SeekFormState.Empty.ToggleDay(SeekDays.Friday).ToggleDay(SeekDays.Friday)
            .PickDiscipline("Hatha").PickDiscipline("Hatha")
            .PickLevel(SeekLevel.Experienced).PickLevel(SeekLevel.Experienced);

        Assert.Equal(SeekFormState.Empty, state);
    }

    [Fact]
    public void AppendTo_EscapesTheValues()
    {
        var url = SeekFormState.AppendTo("/s/demo/x", [new("guestName", "Олена К"), new("what", "a&b")]);

        Assert.Equal("/s/demo/x?guestName=%D0%9E%D0%BB%D0%B5%D0%BD%D0%B0%20%D0%9A&what=a%26b", url);
    }
}
