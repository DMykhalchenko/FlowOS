// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class TeacherActivationCohortsTests
{
    // A Thursday. The six weeks shown start on Monday 2 November and end with the week of 7 December; the week of 14 December is still running.
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset FirstWeekMonday = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);

    private static TeacherActivationFacts Teacher(
        DateTimeOffset signedUp, bool pageReady = true, DateTimeOffset[]? created = null, DateTimeOffset[]? held = null) =>
        new(signedUp, pageReady, created ?? [], held ?? []);

    private static IEnumerable<TeacherActivationFacts> ThreeOnTheFirstWeek(params TeacherActivationFacts[] first)
    {
        var filler = Enumerable.Repeat(Teacher(FirstWeekMonday, pageReady: false), 3 - first.Length);
        return first.Concat(filler);
    }

    [Fact]
    public void AMatureWeek_CountsEachStepOnItsOwnTerms()
    {
        var all = Teacher(FirstWeekMonday, created: [FirstWeekMonday.AddDays(2), FirstWeekMonday.AddDays(12)], held: [FirstWeekMonday.AddDays(25)]);
        var firstOnly = Teacher(FirstWeekMonday, created: [FirstWeekMonday.AddDays(3)]);
        var noPage = Teacher(FirstWeekMonday, pageReady: false, created: [FirstWeekMonday.AddDays(1), FirstWeekMonday.AddDays(2)], held: [FirstWeekMonday.AddDays(25)]);

        var row = Assert.Single(TeacherActivationCohorts.Fold([all, firstOnly, noPage], Now));

        Assert.Equal(new DateOnly(2026, 11, 2), row.WeekStart);
        Assert.False(row.IsOtherWeeks);
        Assert.Equal(3, row.Registered);
        Assert.Equal(2, row.PageReached);
        Assert.Equal(2, row.ClassWithinSevenDays);
        Assert.Equal(1, row.SecondClassWithinFourteenDays);
        Assert.Equal(1, row.ClassHeldInDays22To30);
    }

    [Fact]
    public void AStepWhosePeriodHasNotPassed_IsUnknown_NotZero()
    {
        var week = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
        var row = Assert.Single(TeacherActivationCohorts.Fold(Enumerable.Repeat(Teacher(week), 3), Now));

        Assert.Equal(3, row.PageReached);
        Assert.Null(row.ClassWithinSevenDays);
        Assert.Null(row.SecondClassWithinFourteenDays);
        Assert.Null(row.ClassHeldInDays22To30);
    }

    [Fact]
    public void EachStepBecomesKnownWhenItsPeriodHasPassedForTheLastPersonOfTheWeek()
    {
        // The week of 16 November ends on Monday 23 November: P2 is known from 30 November, P3 from 14 December, P4 from 24 December.
        var week = new DateTimeOffset(2026, 11, 16, 10, 0, 0, TimeSpan.Zero);
        var cohort = Enumerable.Repeat(Teacher(week), 3).ToList();

        var onTheDay = Assert.Single(TeacherActivationCohorts.Fold(cohort, new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero)));
        Assert.NotNull(onTheDay.ClassWithinSevenDays);
        Assert.NotNull(onTheDay.SecondClassWithinFourteenDays);
        Assert.Null(onTheDay.ClassHeldInDays22To30);

        var theDayBefore = Assert.Single(TeacherActivationCohorts.Fold(cohort, new DateTimeOffset(2026, 12, 13, 23, 59, 0, TimeSpan.Zero)));
        Assert.NotNull(theDayBefore.ClassWithinSevenDays);
        Assert.Null(theDayBefore.SecondClassWithinFourteenDays);
    }

    [Fact]
    public void TheEdgesOfThePeriodsCountOnTheInsideOnly()
    {
        var signedUp = FirstWeekMonday;
        var firstOnDay7 = Teacher(signedUp, created: [signedUp.AddDays(7)]);
        var firstAfterDay7 = Teacher(signedUp, created: [signedUp.AddDays(7).AddSeconds(1)]);
        var secondOnDay14 = Teacher(signedUp, created: [signedUp.AddDays(1), signedUp.AddDays(15)]);
        var heldOnDay22 = Teacher(signedUp, held: [signedUp.AddDays(22)]);
        var heldBeforeDay22 = Teacher(signedUp, held: [signedUp.AddDays(22).AddSeconds(-1)]);
        var heldOnDay31 = Teacher(signedUp, held: [signedUp.AddDays(31)]);

        var rows = TeacherActivationCohorts.Fold(
            [firstOnDay7, firstAfterDay7, secondOnDay14, heldOnDay22, heldBeforeDay22, heldOnDay31], Now);
        var row = Assert.Single(rows);

        Assert.Equal(2, row.ClassWithinSevenDays);
        Assert.Equal(1, row.SecondClassWithinFourteenDays);
        Assert.Equal(1, row.ClassHeldInDays22To30);
    }

    [Fact]
    public void ASecondClassNeedsTheFirstOneToHaveCounted()
    {
        var late = Teacher(FirstWeekMonday, created: [FirstWeekMonday.AddDays(9), FirstWeekMonday.AddDays(10)]);

        var row = Assert.Single(TeacherActivationCohorts.Fold(ThreeOnTheFirstWeek(late), Now));

        Assert.Equal(0, row.ClassWithinSevenDays);
        Assert.Equal(0, row.SecondClassWithinFourteenDays);
    }

    [Fact]
    public void AWeekOfFewerThanThree_HasNoRowOfItsOwn()
    {
        var rows = TeacherActivationCohorts.Fold(Enumerable.Repeat(Teacher(FirstWeekMonday), 2), Now);

        Assert.Empty(rows);
    }

    [Fact]
    public void SmallWeeks_AreFoldedIntoOneRowShownOnlyWhenItHoldsThreeOrMore()
    {
        var secondWeek = FirstWeekMonday.AddDays(7);
        var small = new[] { Teacher(FirstWeekMonday), Teacher(FirstWeekMonday), Teacher(secondWeek, pageReady: false), Teacher(secondWeek) };

        var row = Assert.Single(TeacherActivationCohorts.Fold(small, Now));

        Assert.True(row.IsOtherWeeks);
        Assert.Equal(4, row.Registered);
        Assert.Equal(3, row.PageReached);
    }

    [Fact]
    public void AStepOfTheFoldedRow_IsKnownOnlyWhenKnownForEveryWeekInIt()
    {
        var old = new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
        var recent = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

        var row = Assert.Single(TeacherActivationCohorts.Fold([Teacher(old), Teacher(old), Teacher(recent), Teacher(recent)], Now));

        Assert.True(row.IsOtherWeeks);
        Assert.Equal(4, row.PageReached);
        Assert.Null(row.ClassWithinSevenDays);
    }

    [Fact]
    public void TheRunningWeekAndWeeksBeforeTheWindow_AreNotRows()
    {
        var runningWeek = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var beforeTheWindow = FirstWeekMonday.AddDays(-7);

        var rows = TeacherActivationCohorts.Fold(
            [.. Enumerable.Repeat(Teacher(runningWeek), 5), .. Enumerable.Repeat(Teacher(beforeTheWindow), 5)], Now);

        Assert.Empty(rows);
    }

    [Fact]
    public void AWeekOfThreeOrMore_KeepsItsOwnRowBesideTheFoldedOne()
    {
        var secondWeek = FirstWeekMonday.AddDays(7);
        var teachers = Enumerable.Repeat(Teacher(FirstWeekMonday), 3)
            .Concat(Enumerable.Repeat(Teacher(secondWeek), 2))
            .Concat(Enumerable.Repeat(Teacher(secondWeek.AddDays(7)), 1))
            .Concat(Enumerable.Repeat(Teacher(secondWeek.AddDays(14)), 1));

        var rows = TeacherActivationCohorts.Fold(teachers, Now);

        Assert.Collection(
            rows,
            own => { Assert.False(own.IsOtherWeeks); Assert.Equal(new DateOnly(2026, 11, 2), own.WeekStart); Assert.Equal(3, own.Registered); },
            other => { Assert.True(other.IsOtherWeeks); Assert.Equal(4, other.Registered); });
    }
}
