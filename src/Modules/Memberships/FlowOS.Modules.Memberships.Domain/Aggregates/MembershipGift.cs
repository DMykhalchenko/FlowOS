// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

/// <summary>
/// A gift of a SPACE's membership plan (D52-X39, D52-X39a, DEC-426): a buyer pays in advance for a defined KIND of membership for another person, who opens a link and activates it; from then on it
/// is an ordinary <see cref="Membership"/> in the recipient's name. It is a plan, never a sum — there is no amount here to redeem, split or carry a remainder (DEC-004 is not built). The money went to
/// the seller through their provider like any membership's; the gift holds only the reference to what paid for it.
///
/// <para>It is <see cref="ITenantOwned"/>: the seller is a space, and a space reads only its own gifts. The recipient reaches a gift by its <see cref="Code"/> alone (`/gift/{Code}`), which is global and
/// unguessable, and is not a reader of the space's data. A teacher's gift (platform-owned, activated into a teacher's membership) is a second aggregate that shares <see cref="GiftCode"/> and
/// <see cref="GiftState"/> and comes after #9266 (D52-X39a). Domain refusals are <see cref="InvalidOperationException"/> with <c>gift.*</c> keys.</para>
/// </summary>
public sealed class MembershipGift : ITenantOwned, IHasDomainEvents
{
    public const int RecipientNameMaxLength = 100;
    /// <summary>The board <c>BuyPlanGiftErrors</c>: «До 200 символів».</summary>
    public const int WishMaxLength = 200;
    public const int PlanNameMaxLength = Membership.PlanNameMaxLength;
    public const int MaxValidMonths = 36;

    /// <summary>D52-X39 — what «Подарунок дійсний, місяців» offers when a seller turns gift sale on.</summary>
    public const int DefaultValidMonths = 6;

    private readonly List<object> _events = [];

    private MembershipGift() { }

    public MembershipGiftId Id { get; private set; }

    /// <summary>The seller: the space whose plan this is.</summary>
    public TenantId TenantId { get; private set; }

    public GiftCode Code { get; private set; }

    /// <summary>The kind (plan) that was paid for. A label, never a live link: what the recipient gets is built by the plan's rules at activation (D52-X39).</summary>
    public Guid PlanId { get; private set; }

    /// <summary>The plan's name when it was bought — what the recipient and the seller read, even if the plan is renamed or retired.</summary>
    public string PlanName { get; private set; } = string.Empty;

    /// <summary>The purchase that paid for it: what a refund returns (D52-X39). One gift per payment.</summary>
    public Guid PurchaseId { get; private set; }

    /// <summary>The buyer — a private person (пп. 2 п. 291.4 for group 2); no purchase for a company in the first version.</summary>
    public PlatformActorId Buyer { get; private set; }

    /// <summary>The name the buyer gave the recipient, to show on the gift. Not an account and not a link to one.</summary>
    public string RecipientName { get; private set; } = string.Empty;

    /// <summary>The buyer's wish that goes with the gift, or null.</summary>
    public string? Wish { get; private set; }

    public GiftState State { get; private set; }

    public DateTimeOffset IssuedAt { get; private set; }

    /// <summary>The last moment the gift can be activated: the end of the day, in the seller's calendar, that lies the plan's «Подарунок дійсний, місяців» after the day it was issued.</summary>
    public DateTimeOffset ValidUntil { get; private set; }

    /// <summary>Who confirmed the payment by hand (D52-X39b); null for money a provider confirmed.</summary>
    public PlatformActorId? ConfirmedBy { get; private set; }

    public PlatformActorId? ActivatedBy { get; private set; }

    public MembershipId? ActivatedMembershipId { get; private set; }

    public DateTimeOffset? ActivatedAt { get; private set; }

    public DateTimeOffset? ExpiredAt { get; private set; }

    public DateTimeOffset? RefundedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // #11580 — the account merge: the gift the retired account bought, or activated, is the surviving account's now (DEC-137 §4). The one who confirmed its payment by hand is an act of a host, not of the person, and keeps its attribution.
    public void MoveActorOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (Buyer == retired)
            Buyer = survivor;

        if (ActivatedBy == retired)
            ActivatedBy = survivor;
    }

    /// <summary>
    /// #12080 — what an erased gift names its recipient, in place of the name the buyer gave: a word, not a person, so every reader still draws a whole line («Кому: одержувач», the host's list, the buyer's
    /// payments) without a branch of its own. The same word the gift card falls back to while a buyer is still typing (<c>Purchase.Gift.RecipientFallback</c>).
    /// </summary>
    public const string ErasedRecipientName = "одержувач";

    /// <summary>The gift has reached its end: activated, expired or refunded. Nothing more is delivered by it.</summary>
    public bool IsSettled => State != GiftState.Issued;

    /// <summary>
    /// #12080 (owner, 04.12) — a deleted account's words leave the gift once nothing more is delivered by it: the recipient's name becomes <see cref="ErasedRecipientName"/> and the wish is erased. Kept while the gift is Issued, so a paid gift
    /// still reaches its recipient. Answers false, and changes nothing, for an Issued gift; idempotent for a gift already erased. The plan, the dates and the purchase reference stay.
    /// </summary>
    public bool EraseWordsOnceSettled()
    {
        if (!IsSettled)
            return false;

        RecipientName = ErasedRecipientName;
        Wish = null;
        return true;
    }

    /// <summary>Past its date and not yet stored as Expired (the sweep does that). Such a gift already cannot be activated.</summary>
    public bool IsPastDate(DateTimeOffset now) => State == GiftState.Issued && now > ValidUntil;

    /// <summary>
    /// Issues a gift once its payment has settled. <paramref name="code"/> is passed in, not made here, so the caller owns the one place a code is drawn and a test can name it; it must be a code
    /// that is not used by another gift (the database holds that: the code is globally unique).
    /// </summary>
    public static MembershipGift Issue(
        TenantId tenantId,
        Guid planId,
        string? planName,
        Guid purchaseId,
        PlatformActorId buyer,
        string? recipientName,
        string? wish,
        int validMonths,
        GiftCode code,
        DateTimeOffset now,
        TimeZoneInfo sellerZone,
        PlatformActorId? confirmedBy = null)
    {
        if (planId == Guid.Empty || purchaseId == Guid.Empty || code.Value is null)
            throw new InvalidOperationException("gift.invalid");

        var plan = (planName ?? string.Empty).Trim();
        if (plan.Length is 0 or > PlanNameMaxLength)
            throw new InvalidOperationException("gift.plan_name_invalid");

        var (recipient, wishText) = EnsureWords(recipientName, wish);

        if (validMonths is < 1 or > MaxValidMonths)
            throw new InvalidOperationException("gift.valid_months_invalid");

        var gift = new MembershipGift
        {
            Id = MembershipGiftId.New(),
            TenantId = tenantId,
            Code = code,
            PlanId = planId,
            PlanName = plan,
            PurchaseId = purchaseId,
            Buyer = buyer,
            RecipientName = recipient,
            Wish = wishText,
            State = GiftState.Issued,
            IssuedAt = now,
            ConfirmedBy = confirmedBy,
            ValidUntil = LastMoment(now, validMonths, sellerZone),
        };
        gift._events.Add(new MembershipGiftIssued(tenantId, gift.Id, planId, buyer, gift.ValidUntil, now));
        return gift;
    }

    /// <summary>The date a gift issued on <paramref name="issuedDay"/> works to, inclusive — what the offer tells the buyer before they pay.</summary>
    public static DateOnly LastDay(DateOnly issuedDay, int validMonths) => issuedDay.AddMonths(validMonths);

    // D52-X39d: the offer says «дійсний до дати X, після неї договір припиняється», so the date X — the issue's day in the seller's calendar plus the months — is a day the gift still works, to its last second.
    internal static DateTimeOffset LastMoment(DateTimeOffset issuedAt, int validMonths, TimeZoneInfo sellerZone)
    {
        var lastDay = LastDay(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(issuedAt, sellerZone).DateTime), validMonths);
        var nextMidnight = lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(nextMidnight, sellerZone.GetUtcOffset(nextMidnight)).ToUniversalTime().AddSeconds(-1);
    }

    /// <summary>The buyer's two texts as they are stored: the name trimmed and required, the wish trimmed or null. Judged when the gift is asked for (<see cref="MembershipPurchase.RequestGift"/>), so that issuing it after the payment cannot be refused for them.</summary>
    internal static (string RecipientName, string? Wish) EnsureWords(string? recipientName, string? wish)
    {
        var recipient = (recipientName ?? string.Empty).Trim();
        if (recipient.Length is 0 or > RecipientNameMaxLength)
            throw new InvalidOperationException("gift.recipient_name_invalid");

        var wishText = string.IsNullOrWhiteSpace(wish) ? null : wish.Trim();
        if (wishText is { Length: > WishMaxLength })
            throw new InvalidOperationException("gift.wish_too_long");

        return (recipient, wishText);
    }

    /// <summary>
    /// The recipient presses «Активувати»: the gift is spent and <paramref name="membershipId"/> is the ordinary membership made in their name. One activation per gift — the caller reads the gift,
    /// calls this and stores both in one unit of work, and the database refuses a second writer with a concurrency token, so two presses never make two memberships.
    /// </summary>
    public void Activate(PlatformActorId recipient, MembershipId membershipId, DateTimeOffset now)
    {
        switch (State)
        {
            case GiftState.Activated:
                throw new InvalidOperationException("gift.already_activated");
            case GiftState.Refunded:
                throw new InvalidOperationException("gift.refunded");
            case GiftState.Expired:
                throw new InvalidOperationException("gift.expired");
        }

        // Past its date but not yet swept: it is already as good as expired, and saying «expired» is the only honest answer.
        if (IsPastDate(now))
            throw new InvalidOperationException("gift.expired");

        State = GiftState.Activated;
        ActivatedBy = recipient;
        ActivatedMembershipId = membershipId;
        ActivatedAt = now;
        _events.Add(new MembershipGiftActivated(TenantId, Id, recipient, membershipId, now));
    }

    /// <summary>The sweep stores the state Expired for a gift past its date. Idempotent for a gift already Expired; refused for any other that is not due.</summary>
    public void Expire(DateTimeOffset now)
    {
        if (State == GiftState.Expired)
            return;
        if (State != GiftState.Issued)
            throw new InvalidOperationException("gift.not_issued");
        if (!IsPastDate(now))
            throw new InvalidOperationException("gift.not_due");

        State = GiftState.Expired;
        ExpiredAt = now;
        _events.Add(new MembershipGiftExpired(TenantId, Id, now));
    }

    /// <summary>
    /// The buyer is paid back an unactivated gift as an ordinary prepayment (пп. 5 п. 292.11). An Issued gift may be returned before its date (the seller cancels), an Expired one after it; a spent gift
    /// cannot be. Idempotent for a gift already Refunded, so a retried refund does nothing the second time.
    /// </summary>
    public void Refund(DateTimeOffset now)
    {
        if (State == GiftState.Refunded)
            return;
        if (State == GiftState.Activated)
            throw new InvalidOperationException("gift.already_activated");

        State = GiftState.Refunded;
        RefundedAt = now;
        _events.Add(new MembershipGiftRefunded(TenantId, Id, Buyer, now));
    }
}
