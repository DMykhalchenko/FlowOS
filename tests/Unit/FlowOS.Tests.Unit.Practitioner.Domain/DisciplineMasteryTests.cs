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

    // Dedupe is deliberately NOT here: an in-memory check over the actor's credit history is unbounded
    // and races two concurrent outbox deliveries. It lives on the unique index over
    // (ActorId, OccurrenceRef) — see MasteryOccurrenceCreditIsGuardedByTheDatabase below.
    [Fact]
    public void RecordCompletedOccurrence_CountsEachCallBecauseDedupeIsTheDatabaseJob()
    {
        var mastery = NewMastery();
        mastery.GrantBaseUnits("Pilates", At);
        var occurrence = MasteryOccurrenceRef.From(Guid.NewGuid());

        mastery.RecordCompletedOccurrence(occurrence, "Pilates", At);
        mastery.RecordCompletedOccurrence(occurrence, "Pilates", At);

        Assert.Equal(DisciplineMastery.BaseUnitsOnDeclaration + 2, mastery.UnitsFor("Pilates"));
    }

    [Fact]
    public void MasteryOccurrenceCredit_RejectsABlankDisciplineName()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new MasteryOccurrenceCredit(
            new PlatformActorId(Guid.NewGuid()), MasteryOccurrenceRef.From(Guid.NewGuid()), "  ", At));

        Assert.Equal("mastery.discipline_name_required", ex.Message);
    }

    // The base grant is one event's weight, NOT FlowAvatar's 26 — that 26 is a floor on the global
    // Practice scalar, and as a per-discipline additive term it outvoted real practice (#4008 review).
    [Fact]
    public void BaseGrant_IsWorthOneEventNotTheAmbientFloor()
    {
        Assert.Equal(1, DisciplineMastery.BaseUnitsOnDeclaration);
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
