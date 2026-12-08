// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #12093 / DEC-429 — which Pro will end because its card can no longer be charged, and when.
public sealed class CardlessProEndHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ThreeDays = TimeSpan.FromDays(3);

    [Fact]
    public async Task ARevokedCard_GivesTheDateTheSubjectsProEnds()
    {
        var (sub, card) = Paid(endsIn: TimeSpan.FromDays(20), revoked: true);

        var endsAt = await OneAsync(sub, card);

        Assert.Equal(Now.AddDays(20), endsAt);
    }

    [Fact]
    public async Task AnActiveCard_GivesNothing()
    {
        var (sub, card) = Paid(endsIn: TimeSpan.FromDays(20), revoked: false);

        Assert.Null(await OneAsync(sub, card));
    }

    [Fact]
    public async Task TheList_HoldsOnlyTheRevokedCardsEndingWithinTheWindow()
    {
        var soon = Paid(endsIn: TimeSpan.FromDays(2), revoked: true);
        var later = Paid(endsIn: TimeSpan.FromDays(4), revoked: true);
        var charged = Paid(endsIn: TimeSpan.FromDays(2), revoked: false);
        var subscriptions = new FakeSubscriptionRepository(soon.Subscription);
        await subscriptions.AddAsync(later.Subscription, CancellationToken.None);
        await subscriptions.AddAsync(charged.Subscription, CancellationToken.None);
        var handler = new ListCardlessProEndsHandler(subscriptions, new Cards(soon.Card, later.Card, charged.Card), new Clock());

        var found = await handler.HandleAsync(new ListCardlessProEndsQuery(ThreeDays), CancellationToken.None);

        var only = Assert.Single(found);
        Assert.Equal(new CardlessProEnd(soon.Subscription.Id, soon.Subscription.Subject, Now.AddDays(2)), only);
    }

    private static Task<DateTimeOffset?> OneAsync(Subscription sub, BillingPaymentMethod card)
        => new GetCardlessProEndHandler(new FakeSubscriptionRepository(sub), new Cards(card), new Clock())
            .HandleAsync(new GetCardlessProEndQuery(sub.Subject), CancellationToken.None);

    private static (Subscription Subscription, BillingPaymentMethod Card) Paid(TimeSpan endsIn, bool revoked)
    {
        var subject = SubscriptionSubject.Studio(TenantId.New());
        var card = BillingPaymentMethod.Save(subject, BillingProvider.LiqPay, new RecurringToken("token"), "hash", new CardDisplay("visa", "4242"), Now.AddDays(-10));
        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-20), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(card.Id, Now.AddDays(-10));
        sub.Activate(Now.AddDays(-6), Now + endsIn);
        if (revoked)
            card.Revoke(Now.AddDays(-1));
        return (sub, card);
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Cards(params BillingPaymentMethod[] cards) : IBillingPaymentMethodRepository
    {
        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
            => Task.FromResult(cards.SingleOrDefault(c => c.Id == id));

        public Task<IReadOnlyList<BillingPaymentMethod>> GetOfPersonAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => throw new NotSupportedException();


        public Task<bool> IsAccountDeletedAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
