// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Hiding;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// DEC-139 — two independent sources, one effective level (their maximum), an event on every change carrying a
// per-actor increasing version, and nothing of the person's own settings touched.
public sealed class SubjectHidingTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 22, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    private static SubjectHiding NewRow() => SubjectHiding.For(PlatformActorId.New());

    [Fact]
    public void ANewRow_HidesNobody_AndRaisesNothing()
    {
        var row = NewRow();

        Assert.Equal(HidingLevel.None, row.EffectiveLevel);
        Assert.Equal(0, row.Version);
        Assert.Empty(row.DomainEvents);
    }

    [Fact]
    public void HideFromCatalogue_HidesFromTheCatalogueOnly_AndRecordsWhoAndWhen()
    {
        var row = NewRow();

        row.HideFromCatalogue(Operator, Now);

        Assert.Equal(HidingLevel.Catalogue, row.EffectiveLevel);
        Assert.False(row.IsAccountLocked);
        Assert.Equal(Now, row.CatalogueHiddenAtUtc);
        Assert.Equal(Operator, row.CatalogueHiddenBy);
    }

    [Fact]
    public void ClearCatalogueHide_RestoresExactlyThePriorVisibility()
    {
        var row = NewRow();
        row.HideFromCatalogue(Operator, Now);

        row.ClearCatalogueHide(Now.AddHours(1));

        Assert.Equal(HidingLevel.None, row.EffectiveLevel);
        Assert.Null(row.CatalogueHiddenAtUtc);
        Assert.Null(row.CatalogueHiddenBy);
    }

    [Fact]
    public void TheEffectiveLevel_IsTheMaximumOfTheSources()
    {
        var row = NewRow();

        row.HideFromCatalogue(Operator, Now);
        row.LockAccount(Operator, Now);

        Assert.Equal(HidingLevel.Everywhere, row.EffectiveLevel);
    }

    [Fact]
    public void ClearingOneSource_LeavesTheOtherInForce()
    {
        var row = NewRow();
        row.HideFromCatalogue(Operator, Now);
        row.LockAccount(Operator, Now);

        row.ClearAccountLock(Now);
        Assert.Equal(HidingLevel.Catalogue, row.EffectiveLevel);

        row.LockAccount(Operator, Now);
        row.ClearCatalogueHide(Now);
        Assert.Equal(HidingLevel.Everywhere, row.EffectiveLevel);
    }

    [Fact]
    public void EveryChange_RaisesOneEvent_WithTheEffectiveLevelAndAnIncreasingVersion()
    {
        var row = NewRow();

        row.HideFromCatalogue(Operator, Now);
        row.LockAccount(Operator, Now);
        row.ClearAccountLock(Now);
        row.ClearCatalogueHide(Now);

        var events = row.DomainEvents.Cast<SubjectHidingChanged>().ToList();
        Assert.Equal([1L, 2L, 3L, 4L], events.Select(e => e.Version));
        Assert.Equal(
            [HidingLevel.Catalogue, HidingLevel.Everywhere, HidingLevel.Catalogue, HidingLevel.None],
            events.Select(e => e.Level));
        Assert.All(events, e => Assert.Equal(row.ActorId, e.ActorId));
    }

    // A consumer keeps the highest version it has seen and ignores one at or below it, so a redelivered or
    // out-of-order event cannot undo a later one (DEC-139 §7). The version being strictly increasing is what
    // makes that rule sufficient.
    [Fact]
    public void ALowerVersion_IsIgnorableByAConsumer_ThatKeepsTheHighestSeen()
    {
        var row = NewRow();
        row.HideFromCatalogue(Operator, Now);
        row.ClearCatalogueHide(Now);
        var hidden = (SubjectHidingChanged)row.DomainEvents.First();
        var cleared = (SubjectHidingChanged)row.DomainEvents.Last();

        var held = 0L;
        var level = HidingLevel.None;
        foreach (var arriving in new[] { cleared, hidden, cleared })
        {
            if (arriving.Version <= held)
                continue;
            held = arriving.Version;
            level = arriving.Level;
        }

        Assert.Equal(HidingLevel.None, level);
        Assert.Equal(2, held);
    }

    [Fact]
    public void HidingTwice_IsRefused_AndRaisesNoSecondEvent()
    {
        var row = NewRow();
        row.HideFromCatalogue(Operator, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => row.HideFromCatalogue(Operator, Now));

        Assert.Equal("hiding.catalogue_already_hidden", ex.Message);
        Assert.Single(row.DomainEvents);
    }

    [Fact]
    public void ClearingWhatIsNotHidden_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => NewRow().ClearCatalogueHide(Now));

        Assert.Equal("hiding.catalogue_not_hidden", ex.Message);
    }

    [Fact]
    public void LockingTwice_AndUnlockingAnUnlocked_AreRefused()
    {
        var row = NewRow();

        Assert.Equal("hiding.account_not_locked", Assert.Throws<InvalidOperationException>(() => row.ClearAccountLock(Now)).Message);

        row.LockAccount(Operator, Now);
        Assert.Equal("hiding.account_already_locked", Assert.Throws<InvalidOperationException>(() => row.LockAccount(Operator, Now)).Message);
    }

    // The numbers are a contract every consumer's projection stores (HidingLevel's own header).
    [Theory]
    [InlineData(HidingLevel.None, 0)]
    [InlineData(HidingLevel.Catalogue, 1)]
    [InlineData(HidingLevel.Everywhere, 2)]
    public void HidingLevel_KeepsItsNumbers(HidingLevel level, int number) => Assert.Equal(number, (int)level);

    [Fact]
    public void Hide_KeepsTheDisplayReason_AndClearingForgetsIt()
    {
        var row = SubjectHiding.For(PlatformActorId.From(Guid.NewGuid()));

        row.HideFromCatalogue(Operator, Now, "  The photo is not yours.  ");

        Assert.Equal("The photo is not yours.", row.CatalogueDisplayReason);

        row.ClearCatalogueHide(Now);

        Assert.Null(row.CatalogueDisplayReason);
    }

    [Theory]
    [InlineData("too short")]
    [InlineData("")]
    public void Hide_WithADisplayReasonOutOfBounds_IsRefused_AndChangesNothing(string displayReason)
    {
        var row = SubjectHiding.For(PlatformActorId.From(Guid.NewGuid()));

        var ex = Assert.Throws<InvalidOperationException>(() => row.HideFromCatalogue(Operator, Now, displayReason));

        Assert.Equal("hiding.display_reason_required", ex.Message);
        Assert.False(row.IsCatalogueHidden);
        Assert.Empty(row.DomainEvents);
    }
}
