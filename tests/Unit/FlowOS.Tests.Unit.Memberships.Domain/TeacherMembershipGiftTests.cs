// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// #12603 (DEC-426 item 3) — a gift of a teacher's plan: the space gift's life cycle with the teacher as its owner.
public sealed class TeacherMembershipGiftTests
{
    private static readonly DateTimeOffset Now = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly PlatformActorId _recipient = PlatformActorId.New();

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private TeacherMembershipGift Issued(int months = 6) =>
        TeacherMembershipGift.Issue(_teacher, MembershipPlanId.New(), "  8 занять  ", Guid.NewGuid(), _buyer, "  Марія  ", " З днем! ", months, GiftCode.New(), Now, TimeZoneInfo.Utc);

    [Fact]
    public void Issue_StoresTheGiftForTheTeacher_AndRaisesIssuedWithoutTheCodeOrTheName()
    {
        var gift = Issued();

        Assert.Equal(GiftState.Issued, gift.State);
        Assert.Equal(_teacher, gift.ActorId);
        Assert.Equal(("8 занять", "Марія", "З днем!"), (gift.PlanName, gift.RecipientName, gift.Wish));
        Assert.Equal(new DateTimeOffset(Now.UtcDateTime.Date.AddMonths(6).AddDays(1).AddSeconds(-1), TimeSpan.Zero), gift.ValidUntil);
        var issued = Assert.IsType<TeacherMembershipGiftIssued>(Assert.Single(gift.DomainEvents));
        Assert.Equal((_teacher, gift.Id, _buyer), (issued.TeacherId, issued.GiftId, issued.Buyer));
        Assert.DoesNotContain(typeof(TeacherMembershipGiftIssued).GetProperties(), p => p.Name is "Code" or "RecipientName" or "Wish");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(MembershipGift.MaxValidMonths + 1)]
    public void Issue_RefusesValidMonthsOutOfBounds(int months) => Assert.Equal("gift.valid_months_invalid", KeyOf(() => Issued(months)));

    [Fact]
    public void Activate_SpendsTheGiftOnce()
    {
        var gift = Issued();
        var membership = MembershipId.New();

        gift.Activate(_recipient, membership, Now);

        Assert.Equal((GiftState.Activated, _recipient, membership), (gift.State, gift.ActivatedBy!.Value, gift.ActivatedMembershipId!.Value));
        Assert.Equal("gift.already_activated", KeyOf(() => gift.Activate(PlatformActorId.New(), MembershipId.New(), Now)));
        Assert.Equal("gift.already_activated", KeyOf(() => gift.Refund(Now)));
    }

    [Fact]
    public void AGiftPastItsDate_CannotBeActivated_IsExpiredByTheSweep_AndRefunded()
    {
        var gift = Issued();
        var late = gift.ValidUntil.AddSeconds(1);

        Assert.Equal("gift.not_due", KeyOf(() => gift.Expire(Now)));
        Assert.Equal("gift.expired", KeyOf(() => gift.Activate(_recipient, MembershipId.New(), late)));

        gift.Expire(late);
        gift.Expire(late);
        gift.Refund(late);
        gift.Refund(late);

        Assert.Equal(GiftState.Refunded, gift.State);
        Assert.Equal(
            [typeof(TeacherMembershipGiftIssued), typeof(TeacherMembershipGiftExpired), typeof(TeacherMembershipGiftRefunded)],
            gift.DomainEvents.Select(e => e.GetType()));
        Assert.Equal("gift.refunded", KeyOf(() => gift.Activate(_recipient, MembershipId.New(), late)));
    }

    [Fact]
    public void MoveActorOnMerge_FollowsTheTeacherTheBuyerAndTheRecipient_AndNoOneElse()
    {
        var gift = Issued();
        gift.Activate(_recipient, MembershipId.New(), Now);
        var survivor = PlatformActorId.New();

        gift.MoveActorOnMerge(PlatformActorId.New(), survivor);
        Assert.Equal((_teacher, _buyer, _recipient), (gift.ActorId, gift.Buyer, gift.ActivatedBy!.Value));

        gift.MoveActorOnMerge(_teacher, survivor);
        gift.MoveActorOnMerge(_buyer, survivor);
        gift.MoveActorOnMerge(_recipient, survivor);
        Assert.Equal((survivor, survivor, survivor), (gift.ActorId, gift.Buyer, gift.ActivatedBy!.Value));
    }

    [Fact]
    public void WordsAreErasedOnlyOnceTheGiftIsSettled()
    {
        var gift = Issued();

        Assert.False(gift.EraseWordsOnceSettled());
        gift.Activate(_recipient, MembershipId.New(), Now);
        Assert.True(gift.EraseWordsOnceSettled());

        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (gift.RecipientName, gift.Wish));
    }
}
