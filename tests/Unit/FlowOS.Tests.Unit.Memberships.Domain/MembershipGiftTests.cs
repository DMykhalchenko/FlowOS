using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// D52-X39 / DEC-426 — a gift of a space's plan: issued when paid, activated once by the recipient into an ordinary membership, expired by a sweep, refunded to the buyer. Real aggregates,
// synchronously; a fixed instant, never the clock.
public sealed class MembershipGiftTests
{
    private static readonly DateTimeOffset Now = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly PlatformActorId _recipient = PlatformActorId.New();

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private MembershipGift Issued(int months = 6, string? wish = "З днем народження!") =>
        MembershipGift.Issue(_space, Guid.NewGuid(), "  10 занять  ", Guid.NewGuid(), _buyer, "  Марія  ", wish, months, GiftCode.New(), Now, TimeZoneInfo.Utc);

    // D52-X39d — the gift works through the whole of the date it names, in the seller's calendar: bought late in the evening of the 26th in Kyiv, it names the 26th six months on, and summer time moves its last second.
    [Theory]
    [InlineData("2026-11-26T21:30:00Z", "2027-05-26T20:59:59Z")]
    [InlineData("2026-11-26T22:30:00Z", "2027-05-27T20:59:59Z")]
    public void AGiftIsValidToTheEndOfItsLastDay_InTheSellersCalendar(string paid, string lastMoment)
    {
        var kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

        var gift = MembershipGift.Issue(_space, Guid.NewGuid(), "План", Guid.NewGuid(), _buyer, "Марія", null, 6, GiftCode.New(),
            DateTimeOffset.Parse(paid, System.Globalization.CultureInfo.InvariantCulture), kyiv);

        var expected = DateTimeOffset.Parse(lastMoment, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, gift.ValidUntil);
        Assert.False(gift.IsPastDate(expected));
        Assert.True(gift.IsPastDate(expected.AddSeconds(1)));
    }

    [Fact]
    public void Issue_StoresWhatWasPaidFor_ForTheSpace_AndRaisesIssuedWithoutTheCodeOrTheName()
    {
        var gift = Issued();

        Assert.Equal(GiftState.Issued, gift.State);
        Assert.Equal(_space, gift.TenantId);
        Assert.Equal("10 занять", gift.PlanName);
        Assert.Equal("Марія", gift.RecipientName);
        Assert.Equal(_buyer, gift.Buyer);
        Assert.Equal(Now, gift.IssuedAt);
        Assert.Equal(new DateTimeOffset(Now.UtcDateTime.Date.AddMonths(6).AddDays(1).AddSeconds(-1), TimeSpan.Zero), gift.ValidUntil);
        var issued = Assert.IsType<MembershipGiftIssued>(Assert.Single(gift.DomainEvents));
        Assert.Equal((_space, gift.Id, gift.PlanId, _buyer, gift.ValidUntil), (issued.TenantId, issued.GiftId, issued.PlanId, issued.Buyer, issued.ValidUntil));
        Assert.DoesNotContain(typeof(MembershipGiftIssued).GetProperties(), p => p.Name is "Code" or "RecipientName" or "Wish");
    }

    [Fact]
    public void Issue_AGiftHasNoAmount_AndItsWishIsOptional()
    {
        var gift = Issued(wish: "   ");

        Assert.Null(gift.Wish);
        Assert.DoesNotContain(typeof(MembershipGift).GetProperties(), p => p.Name.Contains("Amount") || p.Name.Contains("Balance") || p.Name.Contains("Price"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Issue_WithNoRecipientName_IsRefused(string? name)
    {
        Assert.Equal("gift.recipient_name_invalid", KeyOf(() =>
            MembershipGift.Issue(_space, Guid.NewGuid(), "План", Guid.NewGuid(), _buyer, name, null, 6, GiftCode.New(), Now, TimeZoneInfo.Utc)));
    }

    [Fact]
    public void Issue_RefusesAWishThatIsTooLong_ANameThatIsTooLong_AndAPlanWithNoName()
    {
        Assert.Equal("gift.wish_too_long", KeyOf(() => Issued(wish: new string('x', MembershipGift.WishMaxLength + 1))));
        Assert.Equal("gift.recipient_name_invalid", KeyOf(() =>
            MembershipGift.Issue(_space, Guid.NewGuid(), "План", Guid.NewGuid(), _buyer, new string('x', MembershipGift.RecipientNameMaxLength + 1), null, 6, GiftCode.New(), Now, TimeZoneInfo.Utc)));
        Assert.Equal("gift.plan_name_invalid", KeyOf(() =>
            MembershipGift.Issue(_space, Guid.NewGuid(), " ", Guid.NewGuid(), _buyer, "Марія", null, 6, GiftCode.New(), Now, TimeZoneInfo.Utc)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(37)]
    public void Issue_RefusesAValidityOutsideOneToThirtySixMonths(int months)
    {
        Assert.Equal("gift.valid_months_invalid", KeyOf(() => Issued(months)));
    }

    [Fact]
    public void Issue_RefusesAnEmptyPlanOrPurchaseOrCode()
    {
        Assert.Equal("gift.invalid", KeyOf(() => MembershipGift.Issue(_space, Guid.Empty, "План", Guid.NewGuid(), _buyer, "Марія", null, 6, GiftCode.New(), Now, TimeZoneInfo.Utc)));
        Assert.Equal("gift.invalid", KeyOf(() => MembershipGift.Issue(_space, Guid.NewGuid(), "План", Guid.Empty, _buyer, "Марія", null, 6, GiftCode.New(), Now, TimeZoneInfo.Utc)));
        Assert.Equal("gift.invalid", KeyOf(() => MembershipGift.Issue(_space, Guid.NewGuid(), "План", Guid.NewGuid(), _buyer, "Марія", null, 6, default, Now, TimeZoneInfo.Utc)));
    }

    [Fact]
    public void Activate_SpendsTheGift_ForTheRecipient_AndRaisesActivated()
    {
        var gift = Issued();
        gift.ClearDomainEvents();
        var membership = MembershipId.New();

        gift.Activate(_recipient, membership, Now.AddDays(3));

        Assert.Equal(GiftState.Activated, gift.State);
        Assert.Equal(_recipient, gift.ActivatedBy);
        Assert.Equal(membership, gift.ActivatedMembershipId);
        Assert.Equal(Now.AddDays(3), gift.ActivatedAt);
        var activated = Assert.IsType<MembershipGiftActivated>(Assert.Single(gift.DomainEvents));
        Assert.Equal((_space, gift.Id, _recipient, membership), (activated.TenantId, activated.GiftId, activated.Recipient, activated.MembershipId));
    }

    [Fact]
    public void Activate_AtTheLastMoment_StillWorks_AndOneMomentLaterIsExpired()
    {
        var onTime = Issued();
        onTime.Activate(_recipient, MembershipId.New(), onTime.ValidUntil);
        Assert.Equal(GiftState.Activated, onTime.State);

        var late = Issued();
        Assert.Equal("gift.expired", KeyOf(() => late.Activate(_recipient, MembershipId.New(), late.ValidUntil.AddTicks(1))));
        Assert.Equal(GiftState.Issued, late.State);
        Assert.Null(late.ActivatedMembershipId);
    }

    [Fact]
    public void Activate_OnlyOnce_AndNeverAfterExpiryOrRefund()
    {
        var spent = Issued();
        spent.Activate(_recipient, MembershipId.New(), Now);
        Assert.Equal("gift.already_activated", KeyOf(() => spent.Activate(PlatformActorId.New(), MembershipId.New(), Now)));

        var expired = Issued();
        expired.Expire(expired.ValidUntil.AddDays(1));
        Assert.Equal("gift.expired", KeyOf(() => expired.Activate(_recipient, MembershipId.New(), Now)));

        var refunded = Issued();
        refunded.Refund(Now);
        Assert.Equal("gift.refunded", KeyOf(() => refunded.Activate(_recipient, MembershipId.New(), Now)));
    }

    [Fact]
    public void Expire_StoresTheStateOnlyOncePastTheDate_AndCreatesNoMembership()
    {
        var gift = Issued();
        gift.ClearDomainEvents();

        Assert.Equal("gift.not_due", KeyOf(() => gift.Expire(gift.ValidUntil)));
        Assert.Equal(GiftState.Issued, gift.State);

        gift.Expire(gift.ValidUntil.AddDays(1));

        Assert.Equal(GiftState.Expired, gift.State);
        Assert.Equal(gift.ValidUntil.AddDays(1), gift.ExpiredAt);
        Assert.Null(gift.ActivatedMembershipId);
        Assert.IsType<MembershipGiftExpired>(Assert.Single(gift.DomainEvents));
    }

    [Fact]
    public void Expire_AgainIsANoOp_AndASpentOrRefundedGiftIsNotExpirable()
    {
        var gift = Issued();
        gift.Expire(gift.ValidUntil.AddDays(1));
        gift.ClearDomainEvents();
        gift.Expire(gift.ValidUntil.AddDays(2));
        Assert.Empty(gift.DomainEvents);

        var spent = Issued();
        spent.Activate(_recipient, MembershipId.New(), Now);
        Assert.Equal("gift.not_issued", KeyOf(() => spent.Expire(spent.ValidUntil.AddDays(1))));
    }

    [Fact]
    public void Refund_ReturnsAnUnactivatedGiftToTheBuyer_BeforeOrAfterItsDate_AndRaisesRefunded()
    {
        var early = Issued();
        early.ClearDomainEvents();
        early.Refund(Now.AddDays(1));
        Assert.Equal(GiftState.Refunded, early.State);
        var refunded = Assert.IsType<MembershipGiftRefunded>(Assert.Single(early.DomainEvents));
        Assert.Equal((_space, early.Id, _buyer), (refunded.TenantId, refunded.GiftId, refunded.Buyer));

        var expired = Issued();
        expired.Expire(expired.ValidUntil.AddDays(1));
        expired.Refund(expired.ValidUntil.AddDays(2));
        Assert.Equal(GiftState.Refunded, expired.State);
        Assert.Equal(expired.ValidUntil.AddDays(2), expired.RefundedAt);
    }

    [Fact]
    public void Refund_ASpentGiftIsRefused_AndASecondRefundDoesNothing()
    {
        var spent = Issued();
        spent.Activate(_recipient, MembershipId.New(), Now);
        Assert.Equal("gift.already_activated", KeyOf(() => spent.Refund(Now)));
        Assert.Equal(GiftState.Activated, spent.State);

        var gift = Issued();
        gift.Refund(Now);
        gift.ClearDomainEvents();
        gift.Refund(Now.AddDays(1));
        Assert.Empty(gift.DomainEvents);
        Assert.Equal(Now, gift.RefundedAt);
    }

    [Fact]
    public void IsPastDate_IsTrueOnlyForAnIssuedGiftPastItsDate()
    {
        var gift = Issued();

        Assert.False(gift.IsPastDate(gift.ValidUntil));
        Assert.True(gift.IsPastDate(gift.ValidUntil.AddTicks(1)));
        gift.Expire(gift.ValidUntil.AddDays(1));
        Assert.False(gift.IsPastDate(gift.ValidUntil.AddDays(9)));
    }

    [Fact]
    public void TheGiftStateNumbersAreNotPersisted_SoTheEnumIsStringStored_AndItsNamesAreStable()
    {
        Assert.Equal(["Issued", "Activated", "Expired", "Refunded"], Enum.GetNames<GiftState>());
    }

    [Fact]
    public void ACode_IsTwentyTwoUrlSafeCharacters_AndTwoNewOnesDiffer()
    {
        var a = GiftCode.New();
        var b = GiftCode.New();

        Assert.Equal(GiftCode.Length, a.Value.Length);
        Assert.All(a.Value, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
        Assert.NotEqual(a, b);
        Assert.True(GiftCode.TryParse(a.Value, out var parsed));
        Assert.Equal(a, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("01234567890 12345678901")]
    [InlineData("01234567890123456789+/")]
    public void ACodeThatIsNotOne_DoesNotParse(string? raw)
    {
        Assert.False(GiftCode.TryParse(raw, out _));
    }

    [Fact]
    public void Parse_OfANonCode_IsRefusedWithItsKey()
    {
        Assert.Equal("gift.code_invalid", KeyOf(() => GiftCode.Parse("nope")));
    }
}
