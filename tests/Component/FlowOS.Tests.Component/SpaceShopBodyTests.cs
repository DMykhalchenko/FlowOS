// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #14019 (boards SpaceShop, SpaceShopItemSignedIn) — the shop of a space as the app draws it.
public sealed class SpaceShopBodyTests : FlowOSTestContext
{
    private const string Host = "https://flowos.test";

    private readonly ISpaceShopReader _shops = Substitute.For<ISpaceShopReader>();
    private readonly IPublicShopOrderClient _orders = Substitute.For<IPublicShopOrderClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly ProductDto _mat = new(Guid.NewGuid(), "Mat", "Equipment", 120_000, 3, true, "mat.webp");
    private readonly ProductDto _gone = new(Guid.NewGuid(), "Belt", "Equipment", 28_000, 0, true, null);
    private readonly List<Guid> _opened = [];
    private int _left;
    private int _closed;

    public SpaceShopBodyTests()
    {
        Services.AddSingleton(_shops);
        Services.AddSingleton(_orders);
        _orders.GetTermsAsync(default!, default, default).ReturnsForAnyArgs(new ShopOrderTerms("Main St 12", "Olha", null));
    }

    private void Answers(params ProductDto[] products) =>
        _shops.ReadAsync("lotus", _actor, Arg.Any<CancellationToken>()).Returns(new SpaceShop("Lotus", products, "/media/one.jpg"));

    private IRenderedComponent<SpaceShopBody> Draw(Guid? product = null, ScreenFailure? failure = null) => Render<SpaceShopBody>(p =>
    {
        p.Add(x => x.ActorId, _actor.Value).Add(x => x.Slug, "lotus").Add(x => x.Product, product).Add(x => x.MediaHost, Host)
            .Add(x => x.OnOpen, EventCallback.Factory.Create<Guid>(this, _opened.Add))
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++)).Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _left++));
        if (failure is not null)
            p.AddCascadingValue(failure);
    });

    [Fact]
    public async Task TheShelf_HasThePicturesOfTheSite_AndGivesTheProductToTheHost_AndLeadsToTheSpace()
    {
        Answers(_mat, _gone);
        var cut = Draw();

        Assert.All(cut.FindAll("img"), i => Assert.StartsWith(Host + "/media/", i.GetAttribute("src"), StringComparison.Ordinal));
        Assert.Equal(("‹ Lotus", "/s/lotus"), (cut.Find(".shp-back").TextContent, cut.Find(".shp-back").GetAttribute("href")));
        await cut.Find("a.shp-card").ClickAsync(new());

        Assert.Equal([_mat.Id], _opened);
        Assert.Single(cut.FindAll("a.shp-card"));
        Assert.Single(cut.FindAll("div.shp-card--out"));
    }

    [Fact]
    public void TheOpenProduct_IsOrderedForThePersonOfTheApp_AndTheShelfIsReadAgain()
    {
        Answers(_mat);
        _orders.PlaceAsPersonAsync(default!, default, default).ReturnsForAnyArgs(new ShopOrderResult(new ShopOrderPlaced("Mat", 1, 120_000, new DateTimeOffset(2099, 1, 4, 9, 0, 0, TimeSpan.Zero))));
        var cut = Draw(_mat.Id);

        Assert.Empty(cut.FindAll("form.sos input"));
        cut.Find("form.sos").Submit();

        _orders.Received(1).PlaceAsPersonAsync(Arg.Is<ShopOrderChoice>(c => c.Slug == "lotus" && c.ProductId == _mat.Id && c.Order != null), _actor, Arg.Any<CancellationToken>());
        _shops.Received(2).ReadAsync("lotus", _actor, Arg.Any<CancellationToken>());
        cut.Find("form.sos").Submit();
        Assert.Equal(1, _closed);
    }

    [Fact]
    public void ASoldOutProduct_OpensNothing_AndAnEmptyShelfSaysSo()
    {
        Answers(_gone);
        Assert.Empty(Draw(_gone.Id).FindAll("form.sos"));

        Answers();
        Assert.Single(Draw().FindAll(".shp-empty"));
    }

    [Fact]
    public async Task AFailedRead_IsSaid_AndRepeated_AndTheAskedProductThenOpens()
    {
        _shops.ReadAsync("lotus", _actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no answer"));
        var cut = Draw(_mat.Id);
        var error = cut.FindComponent<FlowErrorState>();
        Assert.Empty(cut.FindAll(".shp-card"));

        Answers(_mat);
        await cut.InvokeAsync(() => error.Instance.OnRetry.InvokeAsync());

        Assert.Empty(cut.FindComponents<FlowErrorState>());
        Assert.Single(cut.FindAll("form.sos"));
    }

    [Fact]
    public void AnUnknownSpace_IsSaid_WithAWayBack_AndAnEndedSessionIsTheHosts()
    {
        _shops.ReadAsync("lotus", _actor, Arg.Any<CancellationToken>()).Returns((SpaceShop?)null);
        var absent = Draw();
        Assert.Single(absent.FindAll("[role=status]"));
        absent.Find(".shp-back").Click();
        Assert.Equal(1, _left);

        var told = new List<Exception>();
        _shops.ReadAsync("lotus", _actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("signed out"));
        var ended = Draw(failure: e => { told.Add(e); return true; });
        Assert.Single(told);
        Assert.Empty(ended.FindComponents<FlowErrorState>());
    }
}
