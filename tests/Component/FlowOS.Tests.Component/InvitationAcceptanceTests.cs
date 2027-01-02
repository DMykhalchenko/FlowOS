// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Resources;
using Bunit;
using Bunit.TestDoubles;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Account;
using FlowOS.Web.Components.Pages.Account;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#14077 — the app's half of `/invite/{Token}`: the site's view over the client, for a person who is signed in.</summary>
public sealed class InvitationAcceptanceTests : FlowOSTestContext
{
    private const string Token = "invitation-invitationx";
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private readonly IInvitationClient _invitations = Substitute.For<IInvitationClient>();

    private static InvitationLanding Landing(InvitationKind kind, InvitationState state = InvitationState.Pending) =>
        new(kind, state, "Olena", "Maria", new DateTimeOffset(2027, 5, 26, 9, 0, 0, TimeSpan.Zero));

    private IRenderedComponent<InvitationAcceptance> Open()
    {
        Services.AddScoped(_ => _invitations);
        return Render<InvitationAcceptance>(p => p.Add(c => c.ActorId, Actor.Value).Add(c => c.Token, Token));
    }

    private void Reads(InvitationLanding landing) => _invitations.ReadAsync(Token, Arg.Any<CancellationToken>()).Returns(landing);

    private string Address => Services.GetRequiredService<BunitNavigationManager>().Uri;

    [Theory]
    [InlineData(InvitationKind.Teacher, "Olena invites you to be a student")]
    [InlineData(InvitationKind.Studio, "Olena invites you to FlowOS")]
    public void APress_AcceptsForThePersonOnce_AndLeadsToTheirFeed(InvitationKind kind, string title)
    {
        Reads(Landing(kind));
        _invitations.AcceptAsync(Token, Actor, Arg.Any<CancellationToken>()).Returns(Landing(kind, InvitationState.Accepted) with { ByThisPress = true });
        var cut = Open();
        Assert.Equal(title, cut.Find(".invite-title").TextContent);
        Assert.Equal("Accept", cut.Find("button.auth-submit").TextContent.Trim());
        Assert.Empty(cut.FindAll(".auth-util"));

        cut.Find("#invite-accept").Submit();

        Assert.EndsWith("/me/feed", Address, StringComparison.Ordinal);
        Assert.Single(_invitations.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IInvitationClient.AcceptAsync));
    }

    // #14131 — the line of the board Invite: the page does not know who the teacher is, so it does not say «її».
    [Fact]
    public void TheClassesOfATeacher_AreTheTeachers_NotHers()
    {
        var uk = new ResourceManager("FlowOS.Web.Resources.Localization.PublicResource", typeof(PublicResource).Assembly).GetString("Invite.Teacher.Calendar", new CultureInfo("uk"));

        Assert.Equal("Заняття викладача — у вашому Календарі, запис у два дотики", uk);
    }

    [Fact]
    public void AnInstructor_IsToldWhereTheClassesWent()
    {
        Reads(Landing(InvitationKind.Instructor));
        _invitations.AcceptAsync(Token, Actor, Arg.Any<CancellationToken>()).Returns(Landing(InvitationKind.Instructor, InvitationState.Accepted) with { ByThisPress = true });
        var cut = Open();

        cut.Find("#invite-accept").Submit();

        Assert.Equal("/calendar", cut.Find("a.auth-submit").GetAttribute("href"));
    }

    [Theory]
    [InlineData(InvitationState.Expired)]
    [InlineData(InvitationState.Revoked)]
    [InlineData(InvitationState.Accepted)]
    [InlineData(InvitationState.Unknown)]
    public void ALinkThatDoesNotOpen_SaysWhy_AndLeadsHome(InvitationState state)
    {
        Reads(Landing(InvitationKind.Instructor, state));
        var cut = Open();

        Assert.NotEmpty(cut.Find(".invite-why strong").TextContent);
        Assert.Equal("/", cut.Find("a.auth-submit").GetAttribute("href"));
        Assert.Empty(cut.FindAll("#invite-accept"));
    }

    [Fact]
    public void AnAddressThatOpenedTooMany_IsToldToWait_NotThatTheLinkIsOld()
    {
        Reads(InvitationLanding.TooMany);
        var cut = Open();

        Assert.Equal("Too many invitations", cut.Find(".invite-title").TextContent);
        Assert.Empty(cut.FindAll(".invite-why"));
    }

    [Fact]
    public void ARefusedPress_SaysWhy_KeepsTheInvitation_AndCanBePressedAgain()
    {
        Reads(Landing(InvitationKind.Teacher));
        _invitations.AcceptAsync(Token, Actor, Arg.Any<CancellationToken>()).Returns(
            _ => throw new InvalidOperationException("relationships.self_edge_forbidden"),
            _ => throw new HttpRequestException("down"),
            _ => Landing(InvitationKind.Teacher, InvitationState.Accepted) with { ByThisPress = true });
        var cut = Open();

        cut.Find("#invite-accept").Submit();
        var refused = cut.Find("[role=alert]").TextContent;
        Assert.NotEmpty(refused);
        Assert.DoesNotContain("self_edge_forbidden", refused, StringComparison.Ordinal);

        cut.Find("#invite-accept").Submit();
        Assert.Equal("That did not work. Try again.", cut.Find("[role=alert]").TextContent);

        cut.Find("#invite-accept").Submit();
        Assert.EndsWith("/me/feed", Address, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInvitationThatCouldNotBeRead_IsNotCalledOld_AndIsReadAgain()
    {
        _invitations.ReadAsync(Token, Arg.Any<CancellationToken>()).Returns(_ => throw new HttpRequestException("down"), _ => Landing(InvitationKind.Teacher));
        var cut = Open();
        Assert.Empty(cut.FindAll(".invite-title"));

        cut.Find("button").Click();

        Assert.NotEmpty(cut.FindAll("#invite-accept"));
    }
}
