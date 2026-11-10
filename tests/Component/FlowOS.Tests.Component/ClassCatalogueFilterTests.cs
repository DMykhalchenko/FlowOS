// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.ClassCatalogue;

namespace FlowOS.Tests.Component;

// #9976 layer 4b — the filters of a catalogue page are query strings that narrow the rows, each one with its control beside it: a filter that keeps everything would pass every «keeps» assertion,
// so each is also shown to drop the row it is meant to drop.
public sealed class ClassCatalogueFilterTests
{
    private static readonly DateTime Today = new(2026, 11, 10);
    private static readonly Guid TeacherA = Guid.NewGuid();

    private static ClassCatalogueRow Row(int dayOffset, string discipline = "Hatha", int? free = 5, long? trial = null, Guid? teacher = null) =>
        new(Guid.NewGuid(), new DateTimeOffset(Today.AddDays(dayOffset).AddHours(18), TimeSpan.Zero), new DateTimeOffset(Today.AddDays(dayOffset).AddHours(19), TimeSpan.Zero),
            "Клас", "yoga", "T", "s", "S", null, 30_000, false, discipline, free, trial, teacher);

    private static IReadOnlyList<ClassCatalogueRow> Apply(ClassCatalogueFilter f, params ClassCatalogueRow[] rows) =>
        f.Apply(rows, utc => utc.UtcDateTime, Today);

    [Fact]
    public void NoFilter_KeepsEveryRow_AndIsNotActive()
    {
        Assert.False(ClassCatalogueFilter.None.IsActive);
        Assert.Equal(2, Apply(ClassCatalogueFilter.None, Row(0), Row(3)).Count);
    }

    [Fact]
    public void ADiscipline_KeepsItsOwnClasses_AndDropsTheOthers()
    {
        var kept = Apply(ClassCatalogueFilter.From("hatha", null, null, null, null), Row(0, "Hatha"), Row(0, "Vinyasa"));

        Assert.Equal("Hatha", Assert.Single(kept).Discipline);
    }

    [Theory]
    [InlineData("today", 0)]
    [InlineData("tomorrow", 1)]
    public void ADay_KeepsThatDayOnly(string day, int offset)
    {
        var kept = Apply(ClassCatalogueFilter.From(null, day, null, null, null), Row(0), Row(1), Row(2));

        Assert.Equal(Today.AddDays(offset), Assert.Single(kept).StartUtc.UtcDateTime.Date);
    }

    [Fact]
    public void TheWeekend_KeepsSaturdayAndSunday()
    {
        // 2026-11-10 is a Tuesday: +4 is Saturday, +5 Sunday.
        var kept = Apply(ClassCatalogueFilter.From(null, "weekend", null, null, null), Row(0), Row(4), Row(5), Row(6));

        Assert.Equal([4, 5], kept.Select(r => (r.StartUtc.UtcDateTime.Date - Today).Days));
    }

    [Fact]
    public void FreeSeats_DropsAFullClassAndOneWithNoCapacity()
    {
        var kept = Apply(ClassCatalogueFilter.From(null, null, "1", null, null), Row(0, free: 3), Row(0, free: 0), Row(0, free: null));

        Assert.Equal(3, Assert.Single(kept).FreeSeats);
    }

    [Fact]
    public void Trial_KeepsOnlyAClassWhoseSpaceOffersOne_FreeOrDiscounted()
    {
        var kept = Apply(ClassCatalogueFilter.From(null, null, null, "1", null), Row(0, trial: 15_000), Row(0, trial: 0), Row(0, trial: null));

        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void ATeacher_KeepsTheirClassesOnly()
    {
        var kept = Apply(ClassCatalogueFilter.From(null, null, null, null, TeacherA.ToString("N")), Row(0, teacher: TeacherA), Row(0, teacher: Guid.NewGuid()), Row(0));

        Assert.Equal(TeacherA, Assert.Single(kept).TeacherId);
    }

    [Theory]
    [InlineData("yesterday", "0", "true")]
    [InlineData("", "yes", "")]
    public void AnUnknownDayOrAFlagThatIsNotOne_IsNoFilter_NotAnError(string day, string free, string trial) =>
        Assert.False(ClassCatalogueFilter.From(null, day, free, trial, null).IsActive);

    [Fact]
    public void TheFilters_Combine()
    {
        var kept = Apply(ClassCatalogueFilter.From("Hatha", "today", "1", null, null), Row(0, "Hatha", 2), Row(0, "Vinyasa", 2), Row(1, "Hatha", 2), Row(0, "Hatha", 0));

        Assert.Single(kept);
    }
}
