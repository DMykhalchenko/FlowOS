using FlowOS.BuildingBlocks.Domain.Platform;
using Xunit;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.Mastery;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class DisciplineMasteryTests
{
    private static readonly DateTimeOffset At = new(2026, 8, 13, 9, 0, 0, TimeSpan.Zero);

    private static DisciplineMastery NewMastery() =>
        DisciplineMastery.Open(new PlatformActorId(Guid.NewGuid()));

    [Fact]
    public void GrantBaseUnits_GivesTheDeclaredDisciplineWeightBeforeAnyEvent()
    {
        var mastery = NewMastery();

        mastery.GrantBaseUnits("Pilates", At);

        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration, mastery.UnitsFor("Pilates"));
    }

    [Fact]
    public void UnitsFor_IsZeroForAnUndeclaredDiscipline()
    {
        var mastery = NewMastery();

        Assert.Equal(0, mastery.UnitsFor("Yin"));
    }

    [Fact]
    public void GrantBaseUnits_IsIdempotentAndDoesNotResetAccumulatedUnits()
    {
        var mastery = NewMastery();
        mastery.GrantBaseUnits("Pilates", At);
        mastery.RecordCompletedOccurrence(MasteryOccurrenceRef.From(Guid.NewGuid()), "Pilates", At);

        mastery.GrantBaseUnits("Pilates", At);

        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration + 1, mastery.UnitsFor("Pilates"));
        Assert.Single(mastery.Units);
    }

    [Fact]
    public void RecordCompletedOccurrence_AddsOneUnitPerCompletedEvent()
    {
        var mastery = NewMastery();
        mastery.GrantBaseUnits("Pilates", At);

        mastery.RecordCompletedOccurrence(MasteryOccurrenceRef.From(Guid.NewGuid()), "Pilates", At);
        mastery.RecordCompletedOccurrence(MasteryOccurrenceRef.From(Guid.NewGuid()), "Pilates", At);

        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration + 2, mastery.UnitsFor("Pilates"));
    }

    [Fact]
    public void RecordCompletedOccurrence_IsIdempotentOnRepeat()
    {
        var mastery = NewMastery();
        mastery.GrantBaseUnits("Pilates", At);
        var occurrence = MasteryOccurrenceRef.From(Guid.NewGuid());

        mastery.RecordCompletedOccurrence(occurrence, "Pilates", At);
        mastery.RecordCompletedOccurrence(occurrence, "Pilates", At);

        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration + 1, mastery.UnitsFor("Pilates"));
        Assert.Single(mastery.CountedOccurrences);
    }

    [Fact]
    public void RecordCompletedOccurrence_GrantsTheBaseWhenTheDisciplineWasNeverDeclared()
    {
        var mastery = NewMastery();

        mastery.RecordCompletedOccurrence(MasteryOccurrenceRef.From(Guid.NewGuid()), "Yin", At);

        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration + 1, mastery.UnitsFor("Yin"));
    }

    [Fact]
    public void Units_AreTrackedPerDisciplineIndependently()
    {
        var mastery = NewMastery();
        mastery.GrantBaseUnits("Pilates", At);
        mastery.GrantBaseUnits("Yin", At);

        mastery.RecordCompletedOccurrence(MasteryOccurrenceRef.From(Guid.NewGuid()), "Pilates", At);

        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration + 1, mastery.UnitsFor("Pilates"));
        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration, mastery.UnitsFor("Yin"));
    }

    [Fact]
    public void DisciplineName_IsMatchedCaseInsensitively()
    {
        var mastery = NewMastery();
        mastery.GrantBaseUnits("Pilates", At);

        mastery.RecordCompletedOccurrence(MasteryOccurrenceRef.From(Guid.NewGuid()), "pilates", At);

        Assert.Single(mastery.Units);
        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration + 1, mastery.UnitsFor("PILATES"));
    }

    [Fact]
    public void GrantBaseUnits_RejectsABlankDisciplineName()
    {
        var mastery = NewMastery();

        var ex = Assert.Throws<InvalidOperationException>(() => mastery.GrantBaseUnits("  ", At));
        Assert.Equal("mastery.discipline_name_required", ex.Message);
    }

    [Fact]
    public void MasteryOccurrenceRef_RejectsAnEmptyGuid()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MasteryOccurrenceRef.From(Guid.Empty));
        Assert.Equal("mastery.occurrence_ref_required", ex.Message);
    }

    [Fact]
    public void Open_RaisesDisciplineMasteryOpened()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());

        var mastery = DisciplineMastery.Open(actorId);

        var opened = Assert.Single(mastery.DomainEvents.OfType<DisciplineMasteryOpened>());
        Assert.Equal(actorId, opened.ActorId);
    }

    [Fact]
    public void RecordCompletedOccurrence_RaisesIncrementedCarryingTheNewTotal()
    {
        var mastery = NewMastery();
        mastery.GrantBaseUnits("Pilates", At);
        mastery.ClearDomainEvents();
        var occurrence = MasteryOccurrenceRef.From(Guid.NewGuid());

        mastery.RecordCompletedOccurrence(occurrence, "Pilates", At);

        var incremented = Assert.Single(mastery.DomainEvents.OfType<DisciplineMasteryIncremented>());
        Assert.Equal("Pilates", incremented.DisciplineName);
        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration + 1, incremented.Units);
        Assert.Equal(occurrence, incremented.OccurrenceRef);
    }

    [Fact]
    public void RecordCompletedOccurrence_RaisesNoEventWhenTheOccurrenceWasAlreadyCounted()
    {
        var mastery = NewMastery();
        var occurrence = MasteryOccurrenceRef.From(Guid.NewGuid());
        mastery.RecordCompletedOccurrence(occurrence, "Pilates", At);
        mastery.ClearDomainEvents();

        mastery.RecordCompletedOccurrence(occurrence, "Pilates", At);

        Assert.Empty(mastery.DomainEvents);
    }

    [Fact]
    public void GrantBaseUnits_RaisesBaseGrantedOnlyOnTheFirstDeclaration()
    {
        var mastery = NewMastery();
        mastery.GrantBaseUnits("Pilates", At);
        mastery.ClearDomainEvents();

        mastery.GrantBaseUnits("Pilates", At);

        Assert.Empty(mastery.DomainEvents);
    }
}
