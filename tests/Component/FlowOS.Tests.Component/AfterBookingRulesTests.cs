// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// #13771, D52-X109 — when «Зберегти на наступний раз?» is asked, and with which rows.
public sealed class AfterBookingRulesTests
{
    private static readonly Guid Person = Guid.NewGuid();
    private static readonly (Guid Id, string Name) Teacher = (Guid.NewGuid(), "Марія Бондар");
    private static readonly (Guid Id, string Name) Space = (Guid.NewGuid(), "Простір Дихання");

    private static AfterBookingFacts Facts() => new(
        Person, Confidential: false, OwnedByActor: false, [("Vinyasa", "Віньяса")], [],
        Teacher, BookedWithTeacher: false, FollowsTeacher: false, Space, BookedInSpace: false, FollowsSpace: false,
        new HashSet<(AfterBookingRowKind, Guid)>());

    private static AfterBookingRowKind[] Kinds(AfterBookingFacts facts) => [.. AfterBookingRules.Missing(facts).Select(r => r.Kind)];

    [Fact]
    public void AFirstBooking_AsksForTheDiscipline_TheTeacherAndTheSpace() =>
        Assert.Equal([AfterBookingRowKind.Discipline, AfterBookingRowKind.Teacher, AfterBookingRowKind.Space], Kinds(Facts()));

    [Fact]
    public void OnlyWhatIsMissingIsListed()
    {
        var rows = Kinds(Facts() with { Studied = ["vinyasa"], FollowsSpace = true });

        Assert.Equal([AfterBookingRowKind.Teacher], rows);
    }

    [Fact]
    public void NothingMissing_IsNoQuestion() =>
        Assert.Empty(Kinds(Facts() with { Studied = ["Vinyasa"], FollowsTeacher = true, FollowsSpace = true }));

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    public void FirstMeansWithThisTeacherOrInThisSpace(bool withTeacher, bool inSpace, bool asked) =>
        Assert.Equal(asked, Kinds(Facts() with { BookedWithTeacher = withTeacher, BookedInSpace = inSpace }).Length > 0);

    [Fact]
    public void WithNoSpace_AndAKnownTeacher_ThereIsNoQuestion() =>
        Assert.Empty(Kinds(Facts() with { Space = null, BookedWithTeacher = true }));

    [Fact]
    public void AFullDisciplineList_DoesNotStopTheFavourites()
    {
        var full = Enumerable.Range(0, DisciplineSelectionLimit.Max).Select(i => $"d{i}").ToList();

        Assert.Equal([AfterBookingRowKind.Teacher, AfterBookingRowKind.Space], Kinds(Facts() with { Studied = full }));
    }

    [Fact]
    public void WhatWasAskedOnce_IsNotAskedAgain()
    {
        var asked = new HashSet<(AfterBookingRowKind, Guid)>
        {
            (AfterBookingRowKind.Discipline, AfterBookingRules.DisciplineId("VINYASA")),
            (AfterBookingRowKind.Teacher, Teacher.Id),
        };

        Assert.Equal([AfterBookingRowKind.Space], Kinds(Facts() with { Asked = asked }));
    }

    [Fact]
    public void OnesOwnClass_AsksNothing()
    {
        Assert.Empty(Kinds(Facts() with { OwnedByActor = true }));
        Assert.Empty(Kinds(Facts() with { Teacher = (Person, "Я") }));
    }

    [Fact]
    public void AConfidentialClass_AsksNothing() => Assert.Empty(Kinds(Facts() with { Confidential = true }));
}
