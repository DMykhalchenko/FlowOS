// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Account;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Pages.Account;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #11604 — `/invite/{token}` is initialised twice, and only the first time has a request. A refused address must stay
/// refused when the circuit starts, and a navigation inside an open circuit is counted against the circuit's address.
/// </summary>
public sealed class InvitePageRateLimitTests : FlowOSTestContext
{
    private const string Address = "203.0.113.7";

    private readonly ITeacherStudentInvitationClient _invitations = Substitute.For<ITeacherStudentInvitationClient>();

    private IRenderedComponent<InvitePage> RenderInvite(HttpContext? http, bool spent)
    {
        _invitations.PreviewAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TeacherInvitationLanding(TeacherInvitationPreviewState.Acceptable, "Olena", "Maria"));

        var limiter = new TeacherInvitationRateLimiter(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:TeacherInvitation:LookupPerIpPermitLimit"] = "1" })
            .Build());
        if (spent)
            Assert.True(limiter.TryAcquireLookup(Address));

        Services.AddSingleton(limiter);
        Services.AddSingleton(new PublicBookingCircuitClientIp { Value = Address });
        Services.AddScoped(_ => new InvitationLandingResolver(_invitations, null!, null!, null!));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()))))
            .AddChildContent<CascadingValue<HttpContext?>>(inner => inner
                .Add(p => p.Value, http)
                .AddChildContent<InvitePage>(page => page.Add(p => p.Token, "token"))));

        return cut.FindComponent<InvitePage>();
    }

    private static DefaultHttpContext RequestFromAddress()
    {
        var http = new DefaultHttpContext();
        http.Request.Headers["CF-Connecting-IP"] = Address;
        return http;
    }

    [Fact]
    public void ARefusedRequest_IsToldToWait_AndNothingIsLookedUp()
    {
        var cut = RenderInvite(RequestFromAddress(), spent: true);

        Assert.NotEmpty(cut.FindAll(".invite-lead"));
        _invitations.DidNotReceiveWithAnyArgs().PreviewAsync(default!, default);
    }

    // #11668 (board InviteTooMany): a refused address is told it opened too many invitations, not that the link is out of date — the link was never looked up and may work.
    [Fact]
    public void ARefusedRequest_IsNotToldTheLinkIsOutOfDate()
    {
        var cut = RenderInvite(RequestFromAddress(), spent: true);

        Assert.Equal("Too many invitations", cut.Find(".invite-title").TextContent.Trim());
        Assert.Contains("Too many invitations were opened from this connection", cut.Find(".invite-lead").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("expired", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(cut.FindAll(".invite-why"));
    }

    // The browser tab is part of the answer: it must not say «the link has expired» either.
    [Fact]
    public void ARefusedRequest_HasATabTitleThatDoesNotSayTheLinkIsOutOfDate()
    {
        var cut = RenderInvite(RequestFromAddress(), spent: true);

        var title = Render(cut.FindComponent<PageTitle>().Instance.ChildContent!);

        Assert.Contains("Too many invitations", title.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("expired", title.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ANavigationInsideACircuit_FromARefusedAddress_IsToldToWait_AndNothingIsLookedUp()
    {
        var cut = RenderInvite(http: null, spent: true);

        Assert.NotEmpty(cut.FindAll(".invite-lead"));
        Assert.Empty(cut.FindAll("#invite-accept"));
        _invitations.DidNotReceiveWithAnyArgs().PreviewAsync(default!, default);
    }

    [Fact]
    public void ANavigationInsideACircuit_WithinTheLimit_ShowsTheInvitation()
    {
        var cut = RenderInvite(http: null, spent: false);

        Assert.Empty(cut.FindAll(".invite-lead"));
        Assert.NotEmpty(cut.FindAll("#invite-accept"));
    }
}
