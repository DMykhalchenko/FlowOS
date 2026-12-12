// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #12068 — an executed account deletion leaves no Pro card of the person's own subscription that can still be charged.
public sealed class ErasePersonBillingMethodsHandlerTests
{
    private static readonly DateTimeOffset Saved = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Erased = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Erased;
    }

    private static BillingPaymentMethod Card(SubscriptionSubject subject, string token) =>
        BillingPaymentMethod.Save(subject, BillingProvider.LiqPay, new RecurringToken(token), $"hash-{token}", new CardDisplay("Visa", "4242"), Saved);

    private static (ErasePersonBillingMethodsHandler Handler, ISubscriptionRepository Subscriptions) Build(PlatformActorId actor, params BillingPaymentMethod[] cards)
    {
        var methods = Substitute.For<IBillingPaymentMethodRepository>();
        methods.GetOfPersonAsync(actor, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BillingPaymentMethod>>(cards));
        var subscriptions = Substitute.For<ISubscriptionRepository>();
        return (new ErasePersonBillingMethodsHandler(methods, subscriptions, new FixedClock()), subscriptions);
    }

    [Fact]
    public async Task TheVisitorOfAnUnpaidCheckoutThePersonOpened_IsForgotten()
    {
        var actor = PlatformActorId.New();
        var subscription = Subscription.StartTrial(SubscriptionSubject.Practitioner(actor), SubscriptionPlan.Pro, BillingPeriod.Month, Saved, TimeSpan.FromDays(1));
        subscription.RecordCheckoutVisitor("order", new CheckoutVisitor("11.22", null, AdConsent: false), actor);
        var (handler, subscriptions) = Build(actor);
        subscriptions.FindWithCheckoutVisitorOfAsync(actor, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Subscription>>([subscription]));

        await handler.HandleAsync(new ErasePersonBillingMethodsCommand(actor), CancellationToken.None);

        Assert.Null(subscription.CheckoutClientId);
        await subscriptions.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EveryCardOfThePersonsOwnSubscription_IsRevoked_AndItsTokenErased_AndTheRowKeepsItsBrand()
    {
        var actor = PlatformActorId.New();
        var current = Card(SubscriptionSubject.Practitioner(actor), "tok-current");
        var older = Card(SubscriptionSubject.Practitioner(actor), "tok-older");
        older.Revoke(Saved.AddDays(3));
        var (handler, subscriptions) = Build(actor, current, older);

        var erased = await handler.HandleAsync(new ErasePersonBillingMethodsCommand(actor), CancellationToken.None);

        Assert.Equal(2, erased);
        foreach (var card in new[] { current, older })
        {
            Assert.Equal(BillingPaymentMethodStatus.Revoked, card.Status);
            Assert.Equal(string.Empty, card.Token.Value);
            Assert.Equal(string.Empty, card.TokenHash);
            Assert.Equal("Visa", card.Display.Brand);
        }

        Assert.Equal(Erased, current.RevokedAt);
        Assert.Equal(Saved.AddDays(3), older.RevokedAt);
        Assert.Contains(current.DomainEvents, e => e is BillingMethodTokenErased);
        await subscriptions.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // At-least-once delivery: a second run finds every card already done, changes nothing and does not save.
    [Fact]
    public async Task ARedelivery_FindsNothingLeft_AndDoesNotSave()
    {
        var actor = PlatformActorId.New();
        var card = Card(SubscriptionSubject.Practitioner(actor), "tok");
        var (handler, subscriptions) = Build(actor, card);
        await handler.HandleAsync(new ErasePersonBillingMethodsCommand(actor), CancellationToken.None);
        card.ClearDomainEvents();
        subscriptions.ClearReceivedCalls();

        var again = await handler.HandleAsync(new ErasePersonBillingMethodsCommand(actor), CancellationToken.None);

        Assert.Equal(0, again);
        Assert.Empty(card.DomainEvents);
        await subscriptions.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // DEC-429 — the card is the saver's whatever it pays for: a space's card goes with the account of the person who saved it.
    [Fact]
    public async Task ASpacesCardThePersonSaved_IsRevoked_AndItsTokenErased()
    {
        var actor = PlatformActorId.New();
        var card = BillingPaymentMethod.Save(
            SubscriptionSubject.Studio(TenantId.New()), BillingProvider.LiqPay, new RecurringToken("tok-space"), "hash-space", new CardDisplay("Visa", "4242"), Saved, actor);
        var (handler, _) = Build(actor, card);

        Assert.Equal(1, await handler.HandleAsync(new ErasePersonBillingMethodsCommand(actor), CancellationToken.None));

        Assert.Equal(BillingPaymentMethodStatus.Revoked, card.Status);
        Assert.Equal(string.Empty, card.Token.Value);
    }

    [Fact]
    public async Task APersonWithNoProCard_SavesNothing()
    {
        var (handler, subscriptions) = Build(PlatformActorId.New());

        Assert.Equal(0, await handler.HandleAsync(new ErasePersonBillingMethodsCommand(PlatformActorId.New()), CancellationToken.None));
        await subscriptions.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
