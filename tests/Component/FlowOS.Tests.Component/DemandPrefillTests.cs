using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// #7469 (D25-D3/D4) — «Створити» on «Попит» fills the wizard with what the group holds, and leaves alone what it does not understand.
public sealed class DemandPrefillTests
{
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    private static readonly IReadOnlyList<PickerOption<string>> Disciplines = [new("Sound therapy", "Звукотерапія"), new("Pranayama", "Пранаяма")];

    // Monday 2026-11-09 10:00 UTC is 12:00 in Kyiv (UTC+2).
    private static readonly DateTimeOffset MondayNoon = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ARequest_FillsTheNextMatchingDay_TheTimeAndTheFormat()
    {
        var model = DemandPrefill.TryCreate(null, "wed", "19:00", "group", Disciplines, Studio, MondayNoon);

        Assert.NotNull(model);
        Assert.Equal(new DateOnly(2026, 11, 11), model.Date);
        Assert.Equal(new TimeOnly(19, 0), model.Start);
        Assert.Equal(EventType.Class, model.Type);
    }

    [Fact]
    public void TheSameWeekday_StillAhead_IsToday()
    {
        var model = DemandPrefill.TryCreate(null, "mon", "19:00", "group", Disciplines, Studio, MondayNoon);

        Assert.Equal(new DateOnly(2026, 11, 9), model!.Date);
    }

    [Fact]
    public void TheSameWeekday_AlreadyPassed_IsNextWeek()
    {
        var model = DemandPrefill.TryCreate(null, "mon", "09:00", "group", Disciplines, Studio, MondayNoon);

        Assert.Equal(new DateOnly(2026, 11, 16), model!.Date);
    }

    [Fact]
    public void AnIndividualRequest_IsTheIndividualType_WithOneSeat()
    {
        var model = DemandPrefill.TryCreate(null, "sat", "10:00", "individual", Disciplines, Studio, MondayNoon);

        Assert.Equal(EventType.Individual, model!.Type);
        Assert.Equal(1, model.Seats);
        Assert.Equal(new DateOnly(2026, 11, 14), model.Date);
    }

    [Fact]
    public void ADiscipline_IsMatchedByItsNameWithoutCase()
    {
        var model = DemandPrefill.TryCreate("pranayama", null, null, null, Disciplines, Studio, MondayNoon);

        Assert.Equal("Pranayama", model!.Discipline);
    }

    [Theory]
    [InlineData("Unknown discipline", null, null, null)]
    [InlineData(null, "someday", "19:00", null)]
    [InlineData(null, null, null, "online")]
    [InlineData(null, null, null, null)]
    public void NothingTheWizardUnderstands_LeavesItsOwnDefault(string? discipline, string? days, string? from, string? format) =>
        Assert.Null(DemandPrefill.TryCreate(discipline, days, from, format, Disciplines, Studio, MondayNoon));

    [Fact]
    public void ADayWithoutAValidTime_KeepsTheWizardsOwnStart()
    {
        var model = DemandPrefill.TryCreate(null, "wed", "junk", "group", Disciplines, Studio, MondayNoon);

        Assert.Equal(new DateOnly(2026, 11, 11), model!.Date);
        Assert.Equal(EventWizardModel.CreateDefault(Studio, MondayNoon).Start, model.Start);
    }
}
