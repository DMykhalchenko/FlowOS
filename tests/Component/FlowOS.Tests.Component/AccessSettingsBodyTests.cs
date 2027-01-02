using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Web.Access;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-257 / #7446 — «Доступи»: the owner sees and changes the list; an administrator sees it read-only (boards Access, AccessAdmin, AccessEmpty, AccessInvite*, AccessSheet).
public sealed class AccessSettingsBodyTests : FlowOSTestContext
{
    private readonly ISpaceAccessClient _client = Substitute.For<ISpaceAccessClient>();
    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _viewer = new(Guid.NewGuid());

    public AccessSettingsBodyTests()
    {
        Services.AddSingleton(_client);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
    }

    private SpaceAccessPerson Person(string name, SpaceRole role, SpaceMemberStatus status = SpaceMemberStatus.Active, bool viewer = false) =>
        new(viewer ? _viewer : new PlatformActorId(Guid.NewGuid()), name, null, role, status, status == SpaceMemberStatus.Active ? new DateTimeOffset(2026, 6, 12, 0, 0, 0, TimeSpan.Zero) : null, viewer);

    private void Returns(bool viewerIsOwner, SpaceAccessPerson[] owners, params SpaceAccessPerson[] administrators) =>
        _client.GetAsync(_space, _viewer, Arg.Any<CancellationToken>()).Returns(new SpaceAccessView(owners, administrators, viewerIsOwner));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Host"), new Claim("platform_actor_id", _viewer.Value.ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<AccessSettingsBody>(body => body.Add(b => b.Tenant, _space)));
    }

    [Fact]
    public void TheOwner_SeesThemselvesAndTheAdministrators_AndCanAddAndOpenOne()
    {
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)],
            Person("Anna Melnyk", SpaceRole.Administrator), Person("Maria Bondar", SpaceRole.Administrator, SpaceMemberStatus.Invited));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Olena Koval", cut.Markup));
        Assert.Equal(3, cut.FindAll(".ac-row").Count);
        Assert.Equal(2, cut.FindAll("button[name=access-member-open]").Count);
        Assert.NotEmpty(cut.FindAll("button[name=access-invite-open]"));
        Assert.Contains("ac-owner-only", cut.Markup);
        Assert.DoesNotContain("Settings.Access.", cut.Markup);
    }

    [Fact]
    public void AnAdministrator_SeesTheListReadOnly_NoAddNoOpenableRows()
    {
        Returns(false, [Person("Olena Koval", SpaceRole.Owner)],
            Person("Anna Melnyk", SpaceRole.Administrator, viewer: true), Person("Maria Bondar", SpaceRole.Administrator, SpaceMemberStatus.Invited));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Anna Melnyk", cut.Markup));
        Assert.Empty(cut.FindAll("button[name=access-invite-open]"));
        Assert.Empty(cut.FindAll("button[name=access-member-open]"));
        Assert.Contains("ac-owner-only", cut.Markup);
    }

    [Fact]
    public void ASpaceWithNoAdministrators_SaysSoInOneLine_AndOffersTheAdd()
    {
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)]);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ac-empty")));
        Assert.Empty(cut.FindAll("button[name=access-member-open]"));
        Assert.NotEmpty(cut.FindAll("button[name=access-invite-open]"));
    }

    [Fact]
    public void AFailedLoad_ShowsTheRetryState_NotAnEmptyList()
    {
        _client.GetAsync(_space, _viewer, Arg.Any<CancellationToken>()).Returns<Task<SpaceAccessView>>(_ => throw new InvalidOperationException("boom"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ac-list")));
        Assert.Empty(cut.FindAll("button[name=access-invite-open]"));
    }

    private async Task SendInviteAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string email)
    {
        cut.WaitForAssertion(() => cut.Find("button[name=access-invite-open]").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=access-invite-email]")));
        cut.Find("input[name=access-invite-email]").Input(email);
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        var key = dock.Current!.Keys!.Single();
        Assert.True(key.Enabled);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
    }

    [Fact]
    public async Task TheInviteSheet_ShowsTheRefusalUnderTheField_AndStaysOpen_WhenThereIsNoAccount()
    {
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)]);
        _client.InviteAsync(_space, _viewer, "ihor@example.com", Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Fail(SpaceAccessErrors.PersonNotFound));
        var cut = RenderBody();

        await SendInviteAsync(cut, "ihor@example.com");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Find(".avs-error").TextContent));
        Assert.DoesNotContain("Settings.Access.", cut.Find(".avs-error").TextContent);
        Assert.NotEmpty(cut.FindAll("input[name=access-invite-email]"));
    }

    [Fact]
    public async Task TheInviteSheet_ShowsTheBusyRefusal_ForAPersonWhoRunsASpaceOfTheirOwn()
    {
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)]);
        _client.InviteAsync(_space, _viewer, "olha@example.com", Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Fail(SpaceAccessErrors.PersonHasOwnSpace));
        var cut = RenderBody();

        await SendInviteAsync(cut, "olha@example.com");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Find(".avs-error").TextContent));
    }

    [Fact]
    public async Task AnInvitationThatWasSent_ClosesTheSheet_AndReloadsTheList()
    {
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)]);
        _client.InviteAsync(_space, _viewer, "mariia@example.com", Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Ok());
        var cut = RenderBody();

        await SendInviteAsync(cut, "mariia@example.com");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("input[name=access-invite-email]")));
        await _client.Received(2).GetAsync(_space, _viewer, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ANamedAdministratorsCard_ListsWhatTheyCanAndCannotDo()
    {
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)], Person("Anna Melnyk", SpaceRole.Administrator));
        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button[name=access-member-open]").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(4, cut.FindAll(".ams-can").Count);
            Assert.Contains("Anna Melnyk", cut.Find(".ams-title").TextContent);
        });
    }

    // #14082 — the focus enters the card, so Esc is heard there, and closing it hands the focus back to its row.
    [Fact]
    public void OpeningACard_MovesTheFocusIntoIt_AndClosingItGivesTheFocusBack()
    {
        var focus = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        focus.SetupVoid("open", _ => true).SetVoidResult();
        focus.SetupVoid("close", _ => true).SetVoidResult();
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)], Person("Anna Melnyk", SpaceRole.Administrator));
        var cut = RenderBody();

        cut.WaitForAssertion(() => cut.Find("button[name=access-member-open]").Click());
        cut.WaitForAssertion(() => Assert.Single(focus.Invocations["open"]));

        cut.Find("button[name=detail-close]").Click();

        cut.WaitForAssertion(() => Assert.Single(focus.Invocations["close"]));
        Assert.Empty(cut.FindAll(".ams-title"));
    }

    private async Task PressDockKeyAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single().OnClick.InvokeAsync());
    }

    [Fact]
    public async Task RemovingAnAdministrator_AsksOnce_ThenTakesTheAccessAway_AndReloadsTheList()
    {
        var anna = Person("Anna Melnyk", SpaceRole.Administrator);
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)], anna);
        _client.RemoveAsync(_space, _viewer, anna.ActorId, Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Ok());
        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button[name=access-member-open]").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ams-can")));

        await PressDockKeyAsync(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ams-row")));
        await _client.DidNotReceive().RemoveAsync(_space, _viewer, anna.ActorId, Arg.Any<CancellationToken>());

        await PressDockKeyAsync(cut);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ams-row")));
        await _client.Received(1).RemoveAsync(_space, _viewer, anna.ActorId, Arg.Any<CancellationToken>());
        await _client.Received(2).GetAsync(_space, _viewer, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnInvitationThatWaits_IsWithdrawnWithOneKey_WithNoQuestion()
    {
        var maria = Person("Maria Bondar", SpaceRole.Administrator, SpaceMemberStatus.Invited);
        Returns(true, [Person("Olena Koval", SpaceRole.Owner, viewer: true)], maria);
        _client.RemoveAsync(_space, _viewer, maria.ActorId, Arg.Any<CancellationToken>()).Returns(SpaceAccessResult.Ok());
        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button[name=access-member-open]").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ams-note")));

        await PressDockKeyAsync(cut);

        await _client.Received(1).RemoveAsync(_space, _viewer, maria.ActorId, Arg.Any<CancellationToken>());
    }
}
