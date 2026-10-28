// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-384 / #7345 — an occurrence remembers the practices of the class's parts as they stood when it opened, and attending credits each practice once.
public sealed class ActOccurrencePracticedDisciplinesTests
{
    private static readonly DateTimeOffset End = new(2099, 6, 1, 11, 0, 0, TimeSpan.Zero);

    private static TrustSubjectRef Host() => TrustSubjectRef.From(PlatformActorId.New());

    private static ActOccurrence Open(string? discipline, IReadOnlyList<string>? practiced) =>
        ActOccurrence.Open(TenantId.New(), SlotId.New(), Host(), End, discipline, practicedDisciplines: practiced);

    [Fact]
    public void AClassWithNoParts_CreditsJustItsDiscipline_AndStoresNothingMore()
    {
        var occurrence = Open("yoga", null);

        Assert.Empty(occurrence.PracticedDisciplines);
        Assert.Equal(["yoga"], occurrence.CreditedDisciplines);
    }

    [Fact]
    public void AClassOfOnePractice_IsStoredAsNoParts_SoItIsByteIdenticalToBefore()
    {
        var occurrence = Open("yoga", ["yoga"]);

        Assert.Empty(occurrence.PracticedDisciplines);
        Assert.Equal(["yoga"], occurrence.CreditedDisciplines);
    }

    [Fact]
    public void ADifferentPracticePerPart_IsRememberedInOrder_AndEachIsCredited()
    {
        var occurrence = Open("yoga", ["yoga", "breathwork", "meditation"]);

        Assert.Equal(["yoga", "breathwork", "meditation"], occurrence.PracticedDisciplines);
        Assert.Equal(["yoga", "breathwork", "meditation"], occurrence.CreditedDisciplines);
    }

    // Owner 2026-10-28: «віньяса 30 + віньяса 30» is ONE visit of віньяса; different practices count once each.
    [Fact]
    public void TwoPartsOfOnePractice_AreOneCredit_NotTwo()
    {
        var occurrence = Open("vinyasa", ["vinyasa", "Vinyasa", " vinyasa ", "breathwork"]);

        Assert.Equal(["vinyasa", "breathwork"], occurrence.CreditedDisciplines);
    }

    [Fact]
    public void TwoPartsOfOnePracticeAlone_StoreNothing_AndCreditOnce()
    {
        var occurrence = Open("vinyasa", ["vinyasa", "VINYASA"]);

        Assert.Empty(occurrence.PracticedDisciplines);
        Assert.Equal(["vinyasa"], occurrence.CreditedDisciplines);
    }

    // The slot's own discipline is part 0's: a list that opens with another practice is a caller who lost one of them.
    [Fact]
    public void AListThatDoesNotOpenWithTheDiscipline_IsRefused()
    {
        var key = Assert.Throws<InvalidOperationException>(() => Open("yoga", ["breathwork", "yoga"])).Message;

        Assert.Equal("act.practiced_disciplines_disagree", key);
    }

    [Fact]
    public void AClassThatNamedNoPractice_CreditsNothing()
    {
        Assert.Empty(Open(null, null).CreditedDisciplines);
        Assert.Empty(Open("  ", null).CreditedDisciplines);
    }

    [Fact]
    public void TheScheduledOpen_RemembersThePartsToo()
    {
        var occurrence = ActOccurrence.OpenOnSchedule(
            TenantId.New(), SlotId.New(), Host(), End, "yoga", practicedDisciplines: ["yoga", "breathwork"]);

        Assert.Equal(["yoga", "breathwork"], occurrence.CreditedDisciplines);
    }
}
