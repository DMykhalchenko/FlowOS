// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Hiding;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #6043 / DEC-139 — the operator's catalogue hide: a reason, one audit entry per change committed with it, an
// event carrying the effective level, and a refusal that leaves nothing behind.
public sealed class CatalogueHideHandlerTests
{
    private const string Reason = "wrongly public profile, see #4859";
    private const string DisplayReason = "The photo is not yours. Add your own and we restore the page.";

    private static (CatalogueHideHandler Handler, FakeSubjectHidingStore Store, RecordingOperatorAuditRepository Audit) Build()
    {
        var store = new FakeSubjectHidingStore();
        var audit = new RecordingOperatorAuditRepository();
        return (new CatalogueHideHandler(store, audit.Trail()), store, audit);
    }

    [Fact]
    public async Task Hide_CreatesTheRow_RaisesTheEvent_AndWritesOneAuditEntryCommittedWithIt()
    {
        var (handler, store, audit) = Build();
        var actor = Guid.NewGuid();

        await handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, actor, Reason, DisplayReason), CancellationToken.None);

        var row = Assert.Single(store.Rows);
        Assert.True(row.IsCatalogueHidden);
        var changed = Assert.IsType<SubjectHidingChanged>(Assert.Single(row.DomainEvents));
        Assert.Equal((HidingLevel.Catalogue, 1L), (changed.Level, changed.Version));
        Assert.Equal(1, store.SaveCount);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.PractitionersCatalogueHide, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.Practitioner, entry.SubjectKind);
        Assert.Equal(actor, entry.SubjectId);
        Assert.Equal(Reason, entry.Reason);
        Assert.Equal(0, audit.SaveCount);
        var change = Assert.Single(entry.Changes);
        Assert.Equal((OperatorAuditFields.PractitionerCatalogueHidden, "false", "true"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public async Task Clear_RestoresTheActor_AndWritesItsOwnAuditEntry()
    {
        var (handler, store, audit) = Build();
        var actor = Guid.NewGuid();
        await handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, actor, Reason, DisplayReason), CancellationToken.None);

        await handler.ClearAsync(new ClearCatalogueHideCommand(TestOperator.Context, actor, Reason), CancellationToken.None);

        var row = Assert.Single(store.Rows);
        Assert.Equal(HidingLevel.None, row.EffectiveLevel);
        Assert.Equal(2, row.Version);
        Assert.Equal(
            [OperatorAuditActions.PractitionersCatalogueHide, OperatorAuditActions.PractitionersCatalogueClear],
            audit.Entries.Select(e => e.Action));
        var cleared = Assert.Single(audit.Entries[1].Changes);
        Assert.Equal((OperatorAuditFields.PractitionerCatalogueHidden, "true", "false"), (cleared.Field, cleared.Before, cleared.After));
    }

    [Fact]
    public async Task Hide_KeepsTheDisplayReasonApart_FromTheAuditReason_AndRestoreForgetsIt()
    {
        var (handler, store, audit) = Build();
        var actor = Guid.NewGuid();

        await handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, actor, Reason, DisplayReason), CancellationToken.None);

        Assert.Equal(DisplayReason, Assert.Single(store.Rows).CatalogueDisplayReason);
        Assert.Equal(Reason, Assert.Single(audit.Entries).Reason);
        Assert.NotEqual(DisplayReason, audit.Entries[0].Reason);

        await handler.ClearAsync(new ClearCatalogueHideCommand(TestOperator.Context, actor, Reason), CancellationToken.None);

        Assert.Null(store.Rows[0].CatalogueDisplayReason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too short")]
    public async Task Hide_WithoutADisplayReason_IsRefused_AndChangesNothing(string? displayReason)
    {
        var (handler, store, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, Guid.NewGuid(), Reason, displayReason!), CancellationToken.None));

        Assert.Equal("hiding.display_reason_required", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Hide_WithADisplayReasonOverTheLimit_IsRefused()
    {
        var (handler, store, _) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, Guid.NewGuid(), Reason, new string('x', 201)), CancellationToken.None));

        Assert.Equal("hiding.display_reason_required", ex.Message);
        Assert.Equal(0, store.SaveCount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public async Task Hide_WithoutARealReason_IsRefused_AndChangesNothing(string? reason)
    {
        var (handler, store, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, Guid.NewGuid(), reason!, DisplayReason), CancellationToken.None));

        Assert.Equal("hiding.reason_required", ex.Message);
        Assert.Empty(store.Rows);
        Assert.Empty(audit.Entries);
        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public async Task Clear_WithoutARealReason_IsRefused()
    {
        var (handler, _, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.ClearAsync(new ClearCatalogueHideCommand(TestOperator.Context, Guid.NewGuid(), "no"), CancellationToken.None));

        Assert.Equal("hiding.reason_required", ex.Message);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Hide_OfAnActorAlreadyHidden_IsRefused_WithNoSecondEntryOrCommit()
    {
        var (handler, store, audit) = Build();
        var actor = Guid.NewGuid();
        await handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, actor, Reason, DisplayReason), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, actor, Reason, DisplayReason), CancellationToken.None));

        Assert.Equal("hiding.catalogue_already_hidden", ex.Message);
        Assert.Single(audit.Entries);
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public async Task Clear_OfAnActorWithNoRow_IsRefused()
    {
        var (handler, _, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.ClearAsync(new ClearCatalogueHideCommand(TestOperator.Context, Guid.NewGuid(), Reason), CancellationToken.None));

        Assert.Equal("hiding.catalogue_not_hidden", ex.Message);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Clear_LeavesAnAccountLockInForce()
    {
        var (handler, store, _) = Build();
        var actor = Guid.NewGuid();
        await handler.HideAsync(new HideFromCatalogueCommand(TestOperator.Context, actor, Reason, DisplayReason), CancellationToken.None);
        store.Rows[0].LockAccount(PlatformActorId.New(), DateTimeOffset.UtcNow);

        await handler.ClearAsync(new ClearCatalogueHideCommand(TestOperator.Context, actor, Reason), CancellationToken.None);

        Assert.Equal(HidingLevel.Everywhere, store.Rows[0].EffectiveLevel);
    }
}
