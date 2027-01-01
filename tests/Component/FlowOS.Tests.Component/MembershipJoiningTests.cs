// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#14072 — the app's half of `/m/{Code}`: the site's view over the client, for a person who is signed in.</summary>
public sealed class MembershipJoiningTests : FlowOSTestContext
{
    private const string Code = "Ab3_efgh-j0123456789AB";
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private readonly IMembershipInviteClient _invites = Substitute.For<IMembershipInviteClient>();

    private static MembershipInviteSheet Sheet(MembershipInviteState state, bool unlimited = false) => new(
        state, "Olena", "Breath Space", "Family", unlimited ? 0 : 6, unlimited ? 0 : 8, unlimited, ValidUntil: new DateTimeOffset(2027, 5, 26, 20, 0, 0, TimeSpan.Zero));

    private IRenderedComponent<MembershipJoining> Open()
    {
        Services.AddScoped(_ => _invites);
        return Render<MembershipJoining>(p => p.Add(c => c.ActorId, Actor.Value).Add(c => c.Code, Code));
    }

    private void Reads(MembershipInviteSheet sheet) => _invites.ReadAsync(Code, Actor, Arg.Any<CancellationToken>()).Returns(sheet);

    [Fact]
    public void APress_JoinsThePersonOnce_AndTheWayOnIsTheirMemberships()
    {
        Reads(Sheet(MembershipInviteState.Offer));
        _invites.AcceptAsync(Code, Actor, Arg.Any<CancellationToken>()).Returns(Sheet(MembershipInviteState.Joined));
        var cut = Open();
        Assert.Equal("Olena invites you to their membership", cut.Find(".mj-title").TextContent);
        Assert.Equal("6 of 8 left · until 26 May", cut.Find(".mj-card-line").TextContent);
        Assert.Empty(cut.FindAll("a.mj-key"));

        cut.Find("[data-action=join] button").Click();

        Assert.Equal("You have joined", cut.Find(".mj-title").TextContent);
        Assert.Equal("/me/memberships", cut.Find("a.mj-key").GetAttribute("href"));
        Assert.Single(_invites.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IMembershipInviteClient.AcceptAsync));
    }

    [Fact]
    public void AFailedPress_KeepsTheInvitation_AndCanBePressedAgain()
    {
        Reads(Sheet(MembershipInviteState.Offer, unlimited: true));
        _invites.AcceptAsync(Code, Actor, Arg.Any<CancellationToken>()).Returns(_ => throw new HttpRequestException("down"), _ => Sheet(MembershipInviteState.Joined));
        var cut = Open();
        Assert.Equal("Unlimited · until 26 May", cut.Find(".mj-card-line").TextContent);

        cut.Find("[data-action=join] button").Click();
        Assert.Equal("That did not work. Try again.", cut.Find("[role=alert]").TextContent);
        Assert.NotEmpty(cut.FindAll(".mj-card"));

        cut.Find("[data-action=join] button").Click();
        Assert.Equal("You have joined", cut.Find(".mj-title").TextContent);
    }

    [Theory]
    [InlineData(MembershipInviteState.AlreadyOn, "You are already on this membership", "/me/memberships")]
    [InlineData(MembershipInviteState.Full, "No free place", "/")]
    [InlineData(MembershipInviteState.Gone, "This link no longer works", "/")]
    [InlineData(MembershipInviteState.Blocked, "Could not join", "/")]
    [InlineData(MembershipInviteState.Unknown, "Invitation not found", "/")]
    [InlineData(MembershipInviteState.TooMany, "Too many attempts", "/")]
    public void ALinkWithNothingToAccept_SaysWhy_AndOffersOneWayOn(MembershipInviteState state, string title, string href)
    {
        Reads(Sheet(state));
        var cut = Open();

        Assert.Equal(title, cut.Find(".mj-title").TextContent);
        Assert.Equal(href, Assert.Single(cut.FindAll(".mj-key")).GetAttribute("href"));
        Assert.Empty(cut.FindAll(".mj-card"));
    }

    [Fact]
    public void AnInvitationThatCouldNotBeRead_IsNotCalledUnknown_AndIsReadAgain()
    {
        _invites.ReadAsync(Code, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(_ => throw new HttpRequestException("down"), _ => Sheet(MembershipInviteState.Offer));
        var cut = Open();
        Assert.Empty(cut.FindAll(".mj-title"));
        Assert.Contains("Could not load the page", cut.Markup, StringComparison.Ordinal);

        cut.Find("button").Click();

        Assert.Equal("Olena invites you to their membership", cut.Find(".mj-title").TextContent);
    }

    // A second link opened over the first reuses the component: what the first was must not stand under the second's address.
    [Fact]
    public void AnotherCode_IsReadAnew()
    {
        const string second = "Zz9_efgh-j0123456789AB";
        Reads(Sheet(MembershipInviteState.Offer));
        _invites.ReadAsync(second, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(Sheet(MembershipInviteState.Gone));
        var cut = Open();

        cut.Render(p => p.Add(c => c.ActorId, Actor.Value).Add(c => c.Code, second));

        Assert.Equal("This link no longer works", cut.Find(".mj-title").TextContent);
    }
}
