// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: notifications ABOUT the retired client name the survivor, requests still to be
// SENT to it go to the survivor, and action items addressed to it move (the survivor's wins on a duplicate). Delivered requests are history and stay.
public sealed class MoveNotificationRecordsOnClientsMergedHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid SurvivorId = Guid.NewGuid();
    private static readonly Guid RetiredId = Guid.NewGuid();
    private static readonly string FromRef = RecipientRef.ForClient(RetiredId).ToString();
    private static readonly string ToRef = RecipientRef.ForClient(SurvivorId).ToString();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly INotificationErasureStore _subjects = Substitute.For<INotificationErasureStore>();
    private readonly INotificationClientMergeStore _requests = Substitute.For<INotificationClientMergeStore>();
    private readonly IActionItemRepository _items = Substitute.For<IActionItemRepository>();

    public MoveNotificationRecordsOnClientsMergedHandlerTests()
    {
        _subjects.GetBySubjectClientAsync(Tenant, RetiredId, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[]);
        _requests.GetUndeliveredByRecipientAsync(Tenant, Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[]);
        _items.GetByRecipientAcrossTenantsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[]);
    }

    private MoveNotificationRecordsOnClientsMergedHandler Handler() => new(_subjects, _requests, _items);

    private static MoveNotificationRecordsOnClientsMergedCommand Merge() => new(Tenant, SurvivorId, RetiredId);

    private static NotificationRequest About(Guid client) =>
        NotificationRequest.Create(
            Tenant, NotificationChannel.Email, "booking.host_notified", $"actor:{Guid.NewGuid()}", "b", true, false,
            parameters: ImmutableDictionary<string, string>.Empty.Add("Name", "Олена").Add(NotificationParameterKeys.SubjectClientId, client.ToString()));

    private static NotificationRequest To(string recipient, NotificationChannel channel = NotificationChannel.Email, string correlation = "c1") =>
        NotificationRequest.Create(Tenant, channel, "class.reminder", recipient, correlation, true, false);

    private static ActionItem Item(string recipient, Guid subject) =>
        ActionItem.Create(Tenant, ActionItemRecipient.From(RecipientRefOf(recipient)), ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, subject, Now, Now);

    private static RecipientRef RecipientRefOf(string value)
    {
        Assert.True(RecipientRef.TryParse(value, out var parsed));
        return parsed;
    }

    [Fact]
    public async Task ANotificationAboutTheRetiredClient_NowNamesTheSurvivor_AndKeepsItsText()
    {
        var row = About(RetiredId);
        _subjects.GetBySubjectClientAsync(Tenant, RetiredId, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationRequest>)[row], (IReadOnlyList<NotificationRequest>)[]);

        var result = await Handler().HandleAsync(Merge(), CancellationToken.None);

        Assert.Equal(1, result.SubjectsRepointed);
        Assert.Equal(SurvivorId.ToString(), row.Parameters[NotificationParameterKeys.SubjectClientId]);
        Assert.Equal("Олена", row.Parameters["Name"]);
        await _subjects.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARowAboutAnotherClient_IsNotTouched_AndTheLoopEnds()
    {
        var other = About(Guid.NewGuid());
        _subjects.GetBySubjectClientAsync(Tenant, RetiredId, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[other]);

        var result = await Handler().HandleAsync(Merge(), CancellationToken.None);

        Assert.Equal(0, result.SubjectsRepointed);
        await _subjects.Received(1).GetBySubjectClientAsync(Tenant, RetiredId, Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUndeliveredRequestToTheRetiredClient_GoesToTheSurvivor()
    {
        var pending = To(FromRef);
        _requests.GetUndeliveredByRecipientAsync(Tenant, FromRef, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[pending]);

        var result = await Handler().HandleAsync(Merge(), CancellationToken.None);

        Assert.Equal(1, result.RequestsMoved);
        Assert.Equal(ToRef, pending.RecipientRef);
        await _requests.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The filtered unique index would refuse a second Requested row under one (recipient, correlation, channel, template): the survivor's own is the same fact.
    [Fact]
    public async Task ARequestTheSurvivorAlreadyHoldsUnderTheSameKey_IsLeft_NotMoved()
    {
        var pending = To(FromRef);
        _requests.GetUndeliveredByRecipientAsync(Tenant, FromRef, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[pending]);
        _requests.HoldsUndeliveredAsync(Tenant, ToRef, "c1", NotificationChannel.Email, "class.reminder", Arg.Any<CancellationToken>()).Returns(true);

        var result = await Handler().HandleAsync(Merge(), CancellationToken.None);

        Assert.Equal(new MoveNotificationRecordsOnClientsMergedResult(0, 0, 1, 0, 0), result);
        Assert.Equal(FromRef, pending.RecipientRef);
        await _requests.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // Tesseract's review of #11056: a request Failed with a retry coming also moves, and a retry resets it to Requested — so the collision is asked of the survivor's
    // undelivered rows by key whatever the moving row's own status is, and it is asked per row, not against a capped list.
    [Fact]
    public async Task AFailedRequestWithARetryComing_IsLeftToo_WhenTheSurvivorHoldsTheSameKey()
    {
        var retrying = To(FromRef);
        retrying.MarkFailed("a1", "smtp_timeout", Now, willRetry: true);
        _requests.GetUndeliveredByRecipientAsync(Tenant, FromRef, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[retrying]);
        _requests.HoldsUndeliveredAsync(Tenant, ToRef, "c1", NotificationChannel.Email, "class.reminder", Arg.Any<CancellationToken>()).Returns(true);

        var result = await Handler().HandleAsync(Merge(), CancellationToken.None);

        Assert.Equal(1, result.RequestsSkipped);
        Assert.Equal(FromRef, retrying.RecipientRef);
    }

    // More undelivered requests than one batch: the loop reads the next batch until one moves nothing, and a collision left behind is counted once.
    [Fact]
    public async Task MoreThanOneBatchOfRequests_AreAllMoved_AndACollisionIsCountedOnce()
    {
        var first = To(FromRef, correlation: "c1");
        var second = To(FromRef, correlation: "c2");
        var stuck = To(FromRef, correlation: "c3");
        _requests.GetUndeliveredByRecipientAsync(Tenant, FromRef, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationRequest>)[first, stuck], (IReadOnlyList<NotificationRequest>)[second, stuck], (IReadOnlyList<NotificationRequest>)[stuck]);
        _requests.HoldsUndeliveredAsync(Tenant, ToRef, "c3", NotificationChannel.Email, "class.reminder", Arg.Any<CancellationToken>()).Returns(true);

        var result = await Handler().HandleAsync(Merge(), CancellationToken.None);

        Assert.Equal(2, result.RequestsMoved);
        Assert.Equal(1, result.RequestsSkipped);
        Assert.Equal(ToRef, first.RecipientRef);
        Assert.Equal(ToRef, second.RecipientRef);
        Assert.Equal(FromRef, stuck.RecipientRef);
    }

    [Fact]
    public void ADeliveredOrInAppRequest_IsHistoryAndStays()
    {
        var sent = To(FromRef);
        sent.MarkSent("a1", "provider-1", Now);
        var inApp = To(FromRef, NotificationChannel.InApp, "c2");

        Assert.False(sent.MoveUndeliveredRecipient(FromRef, ToRef));
        Assert.False(inApp.MoveUndeliveredRecipient(FromRef, ToRef));
        Assert.Equal(FromRef, sent.RecipientRef);
        Assert.Equal(FromRef, inApp.RecipientRef);
    }

    [Fact]
    public void AFailedRequestWithARetryComing_StillMoves_AndOneWithNone_DoesNot()
    {
        var retrying = To(FromRef);
        retrying.MarkFailed("a1", "smtp_timeout", Now, willRetry: true);
        var dead = To(FromRef, correlation: "c3");
        dead.MarkFailed("a2", "smtp_rejected", Now, willRetry: false);

        Assert.True(retrying.MoveUndeliveredRecipient(FromRef, ToRef));
        Assert.False(dead.MoveUndeliveredRecipient(FromRef, ToRef));
    }

    // The ordering the erasure needs: the merge never raises ClientDataErased for the tombstone, and what it repointed is what the SURVIVOR's later erasure
    // (ScrubSubject) finds. Before the repoint the same scrub of the survivor would have found nothing.
    [Fact]
    public void ARepointedRow_IsFoundByTheSurvivorsLaterErasure_ButNotByTheRetiredOnes()
    {
        var row = About(RetiredId);
        Assert.False(row.ScrubSubject(SurvivorId));

        Assert.True(row.RepointSubjectClient(RetiredId, SurvivorId));

        Assert.False(row.ScrubSubject(RetiredId));
        Assert.True(row.ScrubSubject(SurvivorId));
        Assert.Equal("—", row.Parameters["Name"]);
        Assert.False(row.Parameters.ContainsKey(NotificationParameterKeys.SubjectClientId));
    }

    [Fact]
    public async Task AnActionItemToTheRetiredClient_MovesToTheSurvivor_AndADuplicateIsDropped()
    {
        var subjectA = Guid.NewGuid();
        var subjectB = Guid.NewGuid();
        var movable = Item(FromRef, subjectA);
        var duplicate = Item(FromRef, subjectB);
        var theirs = Item(ToRef, subjectB);
        _items.GetByRecipientAcrossTenantsAsync(FromRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[movable, duplicate]);
        _items.FindAsync(Tenant, ToRef, ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, subjectA, Arg.Any<CancellationToken>()).Returns((ActionItem?)null);
        _items.FindAsync(Tenant, ToRef, ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, subjectB, Arg.Any<CancellationToken>()).Returns(theirs);

        var result = await Handler().HandleAsync(Merge(), CancellationToken.None);

        Assert.Equal(1, result.ItemsMoved);
        Assert.Equal(1, result.ItemsDropped);
        Assert.Equal(ToRef, movable.RecipientRef);
        await _items.Received(1).RemoveAsync(duplicate, Arg.Any<CancellationToken>());
        await _items.DidNotReceive().RemoveAsync(movable, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnItemOfAnotherTenant_UnderTheSameRecipient_IsNotReached()
    {
        var foreign = ActionItem.Create(TenantId.New(), ActionItemRecipient.From(RecipientRefOf(FromRef)), ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Guid.NewGuid(), Now, Now);
        _items.GetByRecipientAcrossTenantsAsync(FromRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[foreign]);

        var result = await Handler().HandleAsync(Merge(), CancellationToken.None);

        Assert.Equal(0, result.ItemsMoved + result.ItemsDropped);
        Assert.Equal(FromRef, foreign.RecipientRef);
        await _items.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
