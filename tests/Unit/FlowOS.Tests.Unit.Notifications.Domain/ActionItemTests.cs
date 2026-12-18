using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// D24-Q15 (2) — the lifecycle of «Потребує дії»: create, show from VisibleFrom, close once, never reopen.
public sealed class ActionItemTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly RecipientRef Teacher = RecipientRef.ForActor(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid Subject = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static ActionItem Item(
        DateTimeOffset? visibleFrom = null, DateTimeOffset? deadline = null, TenantId? tenant = null) =>
        ActionItem.Create(
            tenant ?? TenantId.New(), Teacher, ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Subject,
            visibleFrom ?? Now, Now, deadline);

    [Fact]
    public void Create_StartsOpenWithTheGivenSubject()
    {
        var tenant = TenantId.New();

        var item = Item(tenant: tenant);

        Assert.True(item.IsOpen);
        Assert.Equal(tenant, item.TenantId);
        Assert.Equal(Teacher.ToString(), item.RecipientRef);
        Assert.Equal(Subject, item.SubjectId);
        Assert.Null(item.ClosedAtUtc);
    }

    // D52-T1 (#11005): how an item was closed is stored with the closing, never changed by a later close, and the default for what the world did.
    [Fact]
    public void Resolve_StoresWhoClosedIt_AndALaterCloseChangesNothing()
    {
        var byPerson = Item();
        var byEvent = Item();

        Assert.Equal(ActionItemClosedBy.Event, byEvent.ClosedBy);
        Assert.True(byPerson.Resolve(Now, ActionItemClosedBy.Person));
        Assert.True(byEvent.Resolve(Now));

        Assert.Equal(ActionItemClosedBy.Person, byPerson.ClosedBy);
        Assert.Equal(ActionItemClosedBy.Event, byEvent.ClosedBy);
        Assert.False(byPerson.Resolve(Now.AddHours(1)));
        Assert.Equal(ActionItemClosedBy.Person, byPerson.ClosedBy);
    }

    [Fact]
    public void CloseAsExpired_StoresWhoClosedIt()
    {
        var item = Item();

        Assert.True(item.CloseAsExpired(Now, ActionItemClosedBy.Person));

        Assert.Equal(ActionItemStatus.Expired, item.Status);
        Assert.Equal(ActionItemClosedBy.Person, item.ClosedBy);
    }

    [Fact]
    public void Decline_ClosesTheItemAsRefused_AndOnlyOnce()
    {
        var item = Item();

        Assert.True(item.Decline(Now));
        Assert.False(item.Resolve(Now));

        Assert.Equal(ActionItemStatus.Declined, item.Status);
        Assert.Equal(Now, item.ClosedAtUtc);
    }

    [Fact]
    public void Create_AcceptsAPersonWithNoStudio()
    {
        var item = ActionItem.Create(
            null, Teacher, ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Subject, Now, Now);

        Assert.Null(item.TenantId);
        Assert.True(item.IsOpen);
    }

    [Fact]
    public void Create_RejectsAnEmptyRecipient()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ActionItem.Create(
            TenantId.New(), default, ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Subject, Now, Now));

        Assert.Equal("action_item.recipient_required", ex.Message);
    }

    [Fact]
    public void Create_ForASpace_AddressesTheSpaceNotAPerson()
    {
        var tenant = TenantId.New();

        var item = ActionItem.Create(
            tenant, ActionItemRecipient.ForSpace(tenant), ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Subject, Now, Now);

        Assert.Equal($"space:{tenant.Value}", item.RecipientRef);
        Assert.Equal(tenant, item.TenantId);
    }

    [Fact]
    public void Create_ForASpace_RejectsAnotherTenantOrNone()
    {
        var space = TenantId.New();

        foreach (TenantId? tenant in new TenantId?[] { TenantId.New(), null })
        {
            var ex = Assert.Throws<InvalidOperationException>(() => ActionItem.Create(
                tenant, ActionItemRecipient.ForSpace(space), ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Subject, Now, Now));

            Assert.Equal("action_item.space_recipient_tenant_mismatch", ex.Message);
        }
    }

    [Fact]
    public void Create_WithoutAStudio_RejectsAClientRecipient_AndAcceptsAPerson()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ActionItem.Create(
            null, RecipientRef.ForClient(Guid.NewGuid()), ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Subject, Now, Now));
        Assert.Equal("action_item.studio_less_requires_actor_recipient", ex.Message);

        var item = ActionItem.Create(
            null, RecipientRef.ForActor(Guid.NewGuid()), ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Subject, Now, Now);
        Assert.Null(item.TenantId);
    }

    [Fact]
    public void ASpaceRef_IsNotAParseableDeliveryRef()
    {
        Assert.False(RecipientRef.TryParse($"space:{Guid.NewGuid()}", out _));
    }

    [Fact]
    public void Create_RejectsAnEmptySubject()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ActionItem.Create(
            TenantId.New(), Teacher, ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, Guid.Empty, Now, Now));

        Assert.Equal("action_item.subject_required", ex.Message);
    }

    [Fact]
    public void Create_RejectsADeadlineBeforeTheItemIsVisible()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Item(visibleFrom: Now, deadline: Now.AddMinutes(-1)));

        Assert.Equal("action_item.deadline_before_visible", ex.Message);
    }

    [Fact]
    public void Create_AcceptsADeadlineEqualToVisibleFrom()
    {
        var item = Item(visibleFrom: Now, deadline: Now);

        Assert.Equal(Now, item.DeadlineUtc);
    }

    [Fact]
    public void IsVisibleAt_IsFalseBeforeVisibleFrom_AndTrueFromThenOn()
    {
        var item = Item(visibleFrom: Now.AddHours(1));

        Assert.False(item.IsVisibleAt(Now));
        Assert.False(item.IsVisibleAt(Now.AddHours(1).AddTicks(-1)));
        Assert.True(item.IsVisibleAt(Now.AddHours(1)));
        Assert.True(item.IsVisibleAt(Now.AddDays(2)));
    }

    [Fact]
    public void Resolve_BeforeItIsVisible_ClosesItSoItNeverAppears()
    {
        var item = Item(visibleFrom: Now.AddHours(1));

        Assert.True(item.Resolve(Now));

        Assert.False(item.IsVisibleAt(Now.AddHours(2)));
        Assert.Equal(ActionItemStatus.Done, item.Status);
    }

    [Fact]
    public void Resolve_IsIdempotent_AndKeepsTheFirstClosingTime()
    {
        var item = Item();
        item.Resolve(Now);

        Assert.False(item.Resolve(Now.AddHours(1)));

        Assert.Equal(Now, item.ClosedAtUtc);
    }

    [Fact]
    public void Expire_ClosesAnItemWhoseDeadlineHasPassed()
    {
        var item = Item(deadline: Now.AddHours(1));

        Assert.True(item.Expire(Now.AddHours(1)));

        Assert.Equal(ActionItemStatus.Expired, item.Status);
        Assert.Equal(Now.AddHours(1), item.ClosedAtUtc);
    }

    [Fact]
    public void Expire_DoesNothingBeforeTheDeadline()
    {
        var item = Item(deadline: Now.AddHours(1));

        Assert.False(item.Expire(Now.AddHours(1).AddTicks(-1)));

        Assert.True(item.IsOpen);
    }

    [Fact]
    public void Expire_DoesNothingToAnItemWithNoDeadline()
    {
        var item = Item();

        Assert.False(item.Expire(Now.AddYears(5)));

        Assert.True(item.IsOpen);
    }

    [Fact]
    public void ADoneItem_DoesNotBecomeExpired_WhenTheSweepRunsLate()
    {
        var item = Item(deadline: Now.AddHours(1));
        item.Resolve(Now);

        Assert.False(item.Expire(Now.AddDays(1)));

        Assert.Equal(ActionItemStatus.Done, item.Status);
    }

    [Fact]
    public void AnExpiredItem_CannotBeResolved_AClosedItemNeverReopens()
    {
        var item = Item(deadline: Now.AddHours(1));
        item.Expire(Now.AddHours(2));

        Assert.False(item.Resolve(Now.AddHours(3)));

        Assert.Equal(ActionItemStatus.Expired, item.Status);
        Assert.False(item.IsVisibleAt(Now.AddHours(3)));
    }

    [Fact]
    public void StatusOrdinals_AreFixed()
    {
        Assert.Equal(0, (int)ActionItemStatus.Open);
        Assert.Equal(1, (int)ActionItemStatus.Done);
        Assert.Equal(2, (int)ActionItemStatus.Expired);
    }

    // #8467 — every change a screen can see raises ONE event, so the outbox signals it; a no-op raises none.
    [Fact]
    public void Create_RaisesOpened_ForItsRecipient()
    {
        var item = Item();

        var raised = Assert.IsType<ActionItemChanged>(Assert.Single(item.DomainEvents));
        Assert.Equal(ActionItemChange.Opened, raised.Change);
        Assert.Equal(Teacher.ToString(), raised.RecipientRef);
        Assert.Equal(item.Id, raised.ActionItemId);
        Assert.Equal(item.TenantId, raised.TenantId);
    }

    [Fact]
    public void Resolve_RaisesResolved_OnceNotOnRepeat()
    {
        var item = Item();
        item.ClearDomainEvents();

        item.Resolve(Now);
        item.Resolve(Now);

        Assert.Equal(ActionItemChange.Resolved, Assert.IsType<ActionItemChanged>(Assert.Single(item.DomainEvents)).Change);
    }

    [Fact]
    public void CloseAsExpired_AndExpire_RaiseExpired_OnceNotOnRepeat()
    {
        var closed = Item();
        var swept = Item(deadline: Now.AddHours(1));
        closed.ClearDomainEvents();
        swept.ClearDomainEvents();

        closed.CloseAsExpired(Now);
        closed.CloseAsExpired(Now);
        swept.Expire(Now.AddHours(2));
        swept.Expire(Now.AddHours(2));

        Assert.Equal(ActionItemChange.Expired, Assert.IsType<ActionItemChanged>(Assert.Single(closed.DomainEvents)).Change);
        Assert.Equal(ActionItemChange.Expired, Assert.IsType<ActionItemChanged>(Assert.Single(swept.DomainEvents)).Change);
    }

    [Fact]
    public void AnExpireThatIsNotDue_RaisesNothing()
    {
        var item = Item(deadline: Now.AddHours(1));
        item.ClearDomainEvents();

        item.Expire(Now);

        Assert.Empty(item.DomainEvents);
    }
}
