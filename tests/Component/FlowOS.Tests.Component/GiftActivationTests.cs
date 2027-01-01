// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#14024 — the app's half of `/gift/{Code}`: the site's view over the client, for a person who is signed in.</summary>
public sealed class GiftActivationTests : FlowOSTestContext
{
    private const string Code = "Ab3_efgh-j0123456789AB";
    private static readonly Guid Actor = Guid.NewGuid();

    private readonly IGiftRedemptionClient _gifts = Substitute.For<IGiftRedemptionClient>();

    private static GiftSheet Sheet(GiftView view) => new(view, new GiftDetails(
        Guid.NewGuid(), "Breath Space", "breath", false, "Olena", "Maria", null, new DateTimeOffset(2027, 5, 26, 20, 0, 0, TimeSpan.Zero), null, "8 classes", 8, false, 30, null, PlanScope.Group));

    private IRenderedComponent<GiftActivation> Open(string code = Code)
    {
        Services.AddScoped(_ => _gifts);
        return Render<GiftActivation>(p => p.Add(c => c.ActorId, Actor).Add(c => c.Code, code));
    }

    [Fact]
    public void APress_ActivatesForThePerson_AndTheWayOnIsTheSheetOfClassesOfTheSpace()
    {
        _gifts.ReadAsync(Code, new PlatformActorId(Actor), Arg.Any<CancellationToken>()).Returns(Sheet(GiftView.Offer));
        _gifts.ActivateAsync(Code, new PlatformActorId(Actor), Arg.Any<CancellationToken>()).Returns(Sheet(GiftView.Activated));
        var cut = Open();
        Assert.Empty(cut.FindAll("a.gr-key"));

        cut.Find("button.gr-key").Click();

        Assert.Equal("/s/breath?sheet=sched", cut.Find("a.gr-key").GetAttribute("href"));
        Assert.Single(_gifts.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IGiftRedemptionClient.ActivateAsync));
    }

    [Fact]
    public void AFailedPress_KeepsTheGift_AndCanBePressedAgain()
    {
        _gifts.ReadAsync(Code, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(Sheet(GiftView.Offer));
        _gifts.ActivateAsync(Code, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(_ => throw new HttpRequestException("down"), _ => Sheet(GiftView.Activated));
        var cut = Open();

        cut.Find("button.gr-key").Click();
        Assert.Equal("Something went wrong", cut.Find(".gr-title").TextContent);
        Assert.NotEmpty(cut.FindAll(".gift-card"));

        cut.Find("button.gr-key").Click();
        Assert.Equal("The membership is yours", cut.Find(".gr-title").TextContent);
    }

    [Fact]
    public void AGiftThatCouldNotBeRead_IsNotCalledUnknown_AndIsReadAgain()
    {
        _gifts.ReadAsync(Code, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(_ => throw new HttpRequestException("down"), _ => Sheet(GiftView.Offer));
        var cut = Open();
        Assert.Empty(cut.FindAll(".gr-title"));
        Assert.Contains("Something went wrong", cut.Markup, StringComparison.Ordinal);

        cut.Find("button").Click();

        Assert.Equal("Olena is giving you 8 classes", cut.Find(".gr-title").TextContent);
    }

    [Fact]
    public void AnAddressRefusedForTooManyLinks_IsToldToWait()
    {
        _gifts.ReadAsync(Code, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(GiftSheet.TooMany);

        Assert.Equal("Too many attempts", Open().Find(".gr-title").TextContent);
    }

    // A second link opened over the first reuses the component: what the first was must not stand under the second's address.
    [Fact]
    public void AnotherCode_IsReadAnew()
    {
        const string second = "Zz9_efgh-j0123456789AB";
        _gifts.ReadAsync(Code, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(Sheet(GiftView.Offer));
        _gifts.ReadAsync(second, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(Sheet(GiftView.Taken));
        var cut = Open();

        cut.Render(p => p.Add(c => c.ActorId, Actor).Add(c => c.Code, second));

        Assert.Equal("The gift is already activated", cut.Find(".gr-title").TextContent);
    }
}
