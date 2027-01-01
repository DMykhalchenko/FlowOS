// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>DEC-451 (#13667, #14072) — what the page of the site keeps to itself on `/m/{Code}`: the sign-in, the limit of lookups and the release flag.</summary>
public sealed class MembershipJoinPageTests : FlowOSTestContext
{
    private const string Code = "Ab3_efgh-j0123456789AB";
    private const string CircuitAddress = "203.0.113.7";
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private readonly IMembershipInviteClient _invites = Substitute.For<IMembershipInviteClient>();

    private IRenderedComponent<MembershipJoinPage> Open(bool signedIn, bool released = true, bool spent = false)
    {
        var offer = new MembershipInviteSheet(MembershipInviteState.Offer, "Olena", "Breath Space", "Family", 6, 8);
        _invites.ReadAsync(Code, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(offer);
        _invites.AcceptAsync(Code, Actor, Arg.Any<CancellationToken>()).Returns(offer with { State = MembershipInviteState.Joined });
        var limiter = new GiftLinkRateLimiter(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:GiftLink:LookupPerIpPermitLimit"] = "1" }).Build());
        if (spent)
            limiter.TryAcquireLookup(CircuitAddress);
        Services.AddSingleton(limiter);
        Services.AddSingleton(new PublicBookingCircuitClientIp { Value = CircuitAddress });
        Services.AddScoped(_ => _invites);
        Services.AddSingleton<IReleaseFlagGate>(released ? new OnlyReleaseFlagGate(ReleaseFlags.MembershipsShared) : new OnlyReleaseFlagGate());
        var user = new ClaimsPrincipal(signedIn ? new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Actor.Value.ToString())], "test") : new ClaimsIdentity());
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MembershipJoinPage>(page => page.Add(p => p.Code, Code))).FindComponent<MembershipJoinPage>();
    }

    [Fact]
    public void AVisitorNotSignedIn_SeesTheInvitation_AndTheKeySignsInAndComesBack()
    {
        var key = Assert.Single(Open(signedIn: false).FindAll(".mj-key"));

        Assert.Equal("Sign in and join", key.TextContent);
        Assert.Equal($"/account/sign-in?returnUrl=%2Fm%2F{Code}", key.GetAttribute("href"));
    }

    [Fact]
    public void APersonSignedIn_JoinsWithOnePress()
    {
        var cut = Open(signedIn: true);
        Assert.Empty(cut.FindAll("a.mj-key"));

        cut.Find("[data-action=join] button").Click();

        Assert.Equal("You have joined", cut.Find(".mj-title").TextContent);
    }

    [Theory]
    [InlineData(true, true, "Too many attempts")]
    [InlineData(false, false, "Invitation not found")]
    public void ASpentAddress_AndAFlagThatIsOff_AreAnsweredWithoutLookingTheCodeUp(bool released, bool spent, string title)
    {
        var cut = Open(signedIn: true, released, spent);

        Assert.Equal(title, cut.Find(".mj-title").TextContent);
        Assert.Empty(_invites.ReceivedCalls());
    }
}
