// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12320 layer 7 (board HallOfferSheet): the sheet a host's offer opens on the teacher's side — the hall, the window, the price; «Забронювати» and «Відхилити» are the dock keys.
public sealed class HallOfferSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid OfferId = Guid.NewGuid();

    private readonly IHallSeekOfferClient _client = Substitute.For<IHallSeekOfferClient>();
    private int _answered;

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private IRenderedComponent<HallOfferSheet> Render(HallOfferDto? offer)
    {
        _client.GetAsync(Teacher, OfferId, Arg.Any<CancellationToken>()).Returns(offer);
        Services.AddSingleton(_client);
        return Render<HallOfferSheet>(p => p
            .Add(x => x.Actor, Teacher)
            .Add(x => x.OfferId, OfferId)
            .Add(x => x.OnAnswered, EventCallback.Factory.Create(this, () => _answered++)));
    }

    private static HallOfferDto Weekly(IReadOnlyList<string>? conditions = null) => new(
        OfferId, "Світлий зал", "Простір Дихання", "Поділ", HallSeekDays.Tuesday | HallSeekDays.Thursday, new TimeOnly(19, 0), HallSeekDuration.OneAndHalfHours,
        Weekly: true, new DateOnly(2099, 12, 31), Seats: 14, PriceKopecks: 60000, Conditions: conditions);

    private IRenderedComponent<HallOfferSheet> RenderWithKeys(IReadOnlyList<string>? conditions = null)
    {
        var cut = Render(Weekly(conditions));
        cut.WaitForAssertion(() => Assert.Equal(2, Dock.Current!.Keys!.Count));
        return cut;
    }

    [Fact]
    public void TheSheet_NamesTheHall_TheSpaceAndPlace_TheWindowAndThePrice()
    {
        var cut = RenderWithKeys();

        Assert.Equal("Світлий зал", cut.Find("[data-testid=hall-offer-title]").TextContent);
        Assert.Contains("Простір Дихання", cut.Find("[data-testid=hall-offer-lead]").TextContent);
        Assert.Contains("Поділ", cut.Find("[data-testid=hall-offer-lead]").TextContent);
        Assert.Contains("19:00–20:30", cut.Find("[data-testid=hall-offer-when]").TextContent);
        Assert.Equal("14", cut.Find("[data-testid=hall-offer-seats]").TextContent);
        Assert.Contains("600", cut.Find("[data-testid=hall-offer-price]").TextContent);
    }

    [Fact]
    public void TheConditionsOfThePlace_AreOneRowOfTheBoard()
    {
        var cut = RenderWithKeys(["Укриття", "Килимки"]);

        Assert.Equal("Укриття · Килимки", cut.Find("[data-testid=hall-offer-conditions]").TextContent);
    }

    [Fact]
    public void ThePlaceThatStatesNoConditions_HasNoRow_WhileTheOtherFactsAreDrawn()
    {
        var cut = RenderWithKeys();

        Assert.Equal("14", cut.Find("[data-testid=hall-offer-seats]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=hall-offer-conditions]"));
    }

    [Fact]
    public void AnOfferThatIsGone_SaysSo_AndHasNoKeys()
    {
        var cut = Render(null);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=hall-offer-gone]")));
        Assert.Null(Dock.Current?.Keys);
    }

    [Fact]
    public async Task Book_CallsTheClient_AndTellsTheHostThatItWasAnswered()
    {
        _client.BookAsync(Teacher, OfferId, Arg.Any<CancellationToken>()).Returns(8);
        var cut = RenderWithKeys();

        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        await _client.Received(1).BookAsync(Teacher, OfferId, Arg.Any<CancellationToken>());
        Assert.Equal(1, _answered);
    }

    [Fact]
    public async Task Decline_CallsOnlyTheDecline_AndBooksNothing()
    {
        var cut = RenderWithKeys();

        await cut.InvokeAsync(() => Dock.Current!.Keys![1].OnClick.InvokeAsync());

        await _client.Received(1).DeclineAsync(Teacher, OfferId, Arg.Any<CancellationToken>());
        await _client.DidNotReceive().BookAsync(Teacher, OfferId, Arg.Any<CancellationToken>());
        Assert.Equal(1, _answered);
    }

    [Fact]
    public async Task ATakenWindow_IsNamedByItsDate_AndTheSheetStaysOpen()
    {
        var date = new DateOnly(2099, 12, 21);
        _client.BookAsync(Teacher, OfferId, Arg.Any<CancellationToken>()).Returns<int>(_ => throw new HallSeekWindowTakenException(date));
        var cut = RenderWithKeys();

        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        var error = cut.Find("[data-testid=hall-offer-error]").TextContent;
        Assert.Contains(date.ToString("ddd, d MMMM", CultureInfo.CurrentCulture), error);
        Assert.Equal(0, _answered);
    }
}
