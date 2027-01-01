// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #14051 (boards TeacherBuyPlanGift, TeacherGiftAwaiting, TeacherGiftUnconfirmed, TeacherGiftBought) — a teacher's plan as a gift, as the app orders it.
public sealed class TeacherGiftPurchaseTests : FlowOSTestContext
{
    private const string Slug = "olena";

    private static readonly Guid Teacher = Guid.NewGuid();
    private static readonly DateTimeOffset At = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly TeacherMembershipPlanDto Plan = new(Guid.NewGuid(), "Базовий", 4, false, 30, 80000, true, PlanScope.Group, GiftValidMonths: 6);

    private readonly ITeacherGiftOfferClient _gifts = Substitute.For<ITeacherGiftOfferClient>();
    private readonly PlatformActorId _actor = PlatformActorId.New();
    private readonly List<Guid> _sent = [];
    private readonly List<Guid> _ordered = [];
    private int _left;

    public TeacherGiftPurchaseTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_gifts);
        Reads(null, new TeacherGiftOffer(Teacher, "Olena", Plan, null));
    }

    private static TeacherGiftOrderDto Order(Guid id, TeacherGiftOrderStatus status = TeacherGiftOrderStatus.AwaitingPayment) => new(
        id, Teacher, Plan.Id, 4, false, "Базовий", 80000, 6, "Марія", null, status, At, At.AddDays(7));

    private void Reads(Guid? order, TeacherGiftOffer? offer) => _gifts.GetAsync(Slug, Plan.Id, _actor, order, Arg.Any<CancellationToken>()).Returns(offer);

    private void Answers(params Func<Guid, TeacherGiftOrderDto?>[] answers) =>
        _gifts.OrderAsync(Slug, Plan.Id, _actor, Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _sent.Add(call.ArgAt<Guid>(3));
            return Task.FromResult(answers[_sent.Count - 1](_sent[^1]));
        });

    private IRenderedComponent<TeacherGiftPurchase> Draw(Guid? order = null) => Render<TeacherGiftPurchase>(p => p
        .Add(x => x.ActorId, _actor.Value).Add(x => x.Slug, Slug).Add(x => x.PlanId, Plan.Id).Add(x => x.OrderId, order)
        .Add(x => x.OnOrdered, EventCallback.Factory.Create<Guid>(this, _ordered.Add)).Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _left++)));

    private static void Press(IRenderedComponent<TeacherGiftPurchase> cut) => cut.Find("[data-testid=teacher-gift-order]").Click();

    private static void Name(IRenderedComponent<TeacherGiftPurchase> cut, string name = "Марія") => cut.Find("input[name=gift-recipient]").Change(name);

    [Fact]
    public void AnOrder_WaitsForTheTeacher_AndItsAddressIsTheHosts()
    {
        Answers(id => Order(id));
        var cut = Draw();
        Name(cut, " Марія ");

        Press(cut);

        Assert.Equal(_sent, _ordered);
        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-awaiting]"));
        Assert.Equal($"/me/messages/c/new?with={Teacher}", cut.Find("a.tgb-key").GetAttribute("href"));
        _gifts.Received(1).OrderAsync(Slug, Plan.Id, _actor, Arg.Any<Guid>(), "Марія", Arg.Any<string?>(), Arg.Any<CancellationToken>());

        // The host put the order into the address: nothing is read again for it.
        cut.Render(p => p.Add(x => x.OrderId, _ordered[0]));
        _gifts.DidNotReceive().GetAsync(Slug, Plan.Id, _actor, _ordered[0], Arg.Any<CancellationToken>());
        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-awaiting]"));
    }

    [Fact]
    public void WithoutAName_NothingIsSent()
    {
        var cut = Draw();

        Press(cut);

        _gifts.DidNotReceiveWithAnyArgs().OrderAsync(default!, default, default, default, default, default, default);
        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-order]"));
    }

    // The order may stand already, so it is asked for again by the same name and with the same words.
    [Fact]
    public void AfterALostAnswer_TheNextPressAsksForTheSameOrder_AndTheWordsStand()
    {
        Answers(_ => throw new HttpRequestException("no answer"), id => Order(id));
        var cut = Draw();
        Name(cut);

        Press(cut);

        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-error]"));
        Assert.True(cut.Find("input[name=gift-recipient]").HasAttribute("readonly"));
        Assert.Empty(_ordered);

        Press(cut);

        Assert.Equal(_sent[0], _sent[1]);
        Assert.Equal([_sent[0]], _ordered);
    }

    [Fact]
    public void ARefusal_IsTold_AndTheWordsAreKeptAndCanBeChanged()
    {
        Answers(_ => throw new InvalidOperationException(DomainErrorCodes.Membership.PlanNotGiftable));
        var cut = Draw();
        Name(cut);

        Press(cut);

        Assert.NotEmpty(cut.Find("[data-testid=teacher-gift-error]").TextContent);
        var field = cut.Find("input[name=gift-recipient]");
        Assert.Equal("Марія", field.GetAttribute("value"));
        Assert.False(field.HasAttribute("readonly"));
        Assert.Empty(_ordered);
    }

    [Fact]
    public void ANameTheSaleRefuses_IsSaidAtItsField()
    {
        Answers(_ => throw new InvalidOperationException(DomainErrorCodes.Gift.RecipientNameInvalid));
        var cut = Draw();
        Name(cut);

        Press(cut);

        Assert.Empty(cut.FindAll("[data-testid=teacher-gift-error]"));
        Assert.Equal("true", cut.Find("input[name=gift-recipient]").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void ATeacherGoneMeanwhile_IsNotFound()
    {
        Answers(_ => null);
        var cut = Draw();
        Name(cut);

        Press(cut);

        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-not-found]"));
        Assert.Empty(_ordered);
    }

    [Fact]
    public void BackInFront_AnOrderTheTeacherConfirmed_IsAGiftWithItsLink()
    {
        var id = Guid.NewGuid();
        Reads(id, new TeacherGiftOffer(Teacher, "Olena", null, Order(id)));
        var cut = Draw(id);
        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-awaiting]"));

        Reads(id, new TeacherGiftOffer(Teacher, "Olena", null, Order(id, TeacherGiftOrderStatus.Confirmed) with { GiftCode = "K7Q2M9XR4TBW", GiftValidUntil = At.AddMonths(6) }));
        cut.Instance.LookAgain();

        cut.WaitForAssertion(() => Assert.EndsWith("/gift/K7Q2M9XR4TBW", cut.FindComponent<GiftLinkPanel>().Instance.Link, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("[data-testid=teacher-gift-awaiting]"));
    }

    // «Замовити ще раз» is the same screen without the order: the form is new, and so is the order it will send.
    [Fact]
    public void AClosedOrder_IsOrderedAnew_UnderAnotherName()
    {
        var id = Guid.NewGuid();
        Reads(id, new TeacherGiftOffer(Teacher, "Olena", Plan, Order(id, TeacherGiftOrderStatus.Lapsed)));
        Answers(named => Order(named));
        var cut = Draw(id);
        Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-closed]"));

        cut.Render(p => p.Add(x => x.OrderId, null));
        Name(cut);
        Press(cut);

        Assert.NotEqual(id, Assert.Single(_ordered));
    }

    [Fact]
    public void AReadThatFailed_SaysSo_AndIsTriedAgain()
    {
        _gifts.GetAsync(Slug, Plan.Id, _actor, null, Arg.Any<CancellationToken>())
            .Returns(_ => throw new HttpRequestException("no network"), _ => Task.FromResult<TeacherGiftOffer?>(new TeacherGiftOffer(Teacher, "Olena", Plan, null)));
        var cut = Draw();
        Assert.Empty(cut.FindAll("[data-testid=teacher-gift-order]"));

        cut.FindComponent<FlowErrorState>().Find("button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=teacher-gift-order]")));
    }

    [Fact]
    public void Back_IsTheHosts()
    {
        Draw().Find("button.tgb-back").Click();

        Assert.Equal(1, _left);
    }
}
