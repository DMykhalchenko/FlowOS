using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #9444 layer 6b — «Ведучі» is its own page (owner 04.11): the body of the leaders inside the page's one FlowMasterDetail. The cards and their keys are InstructorsSettingsBodyTests'.
public sealed class InstructorsPageTests : FlowOSTestContext
{
    private readonly IStudioInstructorClient _client = Substitute.For<IStudioInstructorClient>();
    private readonly ILeaderCardClient _cards = Substitute.For<ILeaderCardClient>();
    private readonly Guid _tenantId = Guid.NewGuid();

    public InstructorsPageTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton(_cards);
        var invitations = Substitute.For<IInstructorInvitationClient>();
        invitations.GetPendingTargetsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        Services.AddSingleton(invitations);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
    }

    private static StudioLeaderDto Leader(string name) => new(Guid.NewGuid(), name, null, null, null, false, 0, []);

    private void Returns(params StudioLeaderDto[] leaders) =>
        _client.GetLeadersAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(leaders);

    [Fact]
    public void TheRoute_IsThePageOfLeaders_WithItsOwnHeading_AndTheListOfTheTenant()
    {
        Returns(Leader("Olena Koval"));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Olena Koval", cut.Find(".ld-list").TextContent));
        Assert.DoesNotContain("Settings.", cut.Find(".ld-title").TextContent);
        Assert.NotEmpty(cut.Find(".ld-title").TextContent);
    }

    [Fact]
    public void TheHead_IsPrecededByALinkToTheSettingsTreeOfTheSpace()
    {
        Returns(Leader("Olena Koval"));

        var cut = RenderPage();

        var back = cut.Find("[data-testid=settings-back]");
        Assert.Equal("/settings?place=space", back.GetAttribute("href"));
        Assert.Contains("Settings", back.TextContent);
    }

    [Fact]
    public void ALeaderRow_CarriesAtMostTwoDisciplinesAndTheCountOfTheRest()
    {
        Returns(new StudioLeaderDto(Guid.NewGuid(), "Olena Koval", null, null, null, false, 0, ["Hatha", "Iyengar", "Nidra", "Ashtanga"]));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Hatha, Iyengar · +2", cut.Find(".ld-list").TextContent));
        Assert.DoesNotContain("Nidra", cut.Find(".ld-list").TextContent);
    }

    [Fact]
    public void AnInstructorJustCreated_IsHighlighted_AndToastedWithoutAnAction()
    {
        var made = Leader("Sofia Tkachuk");
        Returns(Leader("Olena Koval"), made);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("created", made.Id));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row--created")));
        Assert.Contains("Sofia Tkachuk", cut.Find(".ld-row--created").TextContent);
        var toast = Services.GetRequiredService<ShellNotices>().Toast;
        Assert.NotNull(toast);
        Assert.Null(toast!.ActionLabel);
    }

    [Fact]
    public void AnAddressOfNobodyHere_SaysSo_BesideTheList()
    {
        Returns(Leader("Olena Koval"));

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("no such host", cut.Find("[data-testid=leader-card-not-found]").TextContent));
        Assert.Empty(cut.FindAll(".fpa-key"));
        Assert.Contains("Olena Koval", cut.Find(".ld-list").TextContent);
    }

    [Fact]
    public void AnOpenCard_IsTheDetailOfOneFlowMasterDetail_BesideTheList()
    {
        var olena = Leader("Olena Koval");
        Returns(olena);
        _cards.GetAsync(new TenantId(_tenantId), olena.Id, Arg.Any<CancellationToken>()).Returns(new LeaderCardDto(olena, "Space", [], [], null, null));

        var cut = RenderPage(olena.Id);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fmd"));
            Assert.NotEmpty(cut.Find(".fmd-master .ld-list").TextContent);
            Assert.NotEmpty(cut.FindAll(".fmd-detail .lc-name"));
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid? leader = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, FlowOSRoles.Host),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", _tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<InstructorsPage>(page => page.Add(p => p.LeaderId, leader)));
    }
}
