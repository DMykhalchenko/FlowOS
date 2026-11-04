using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Crm;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Presentation;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// «Додати учня» (boards StudentAdd, StudentAddInvite, DeskStudentAdd, InviteStudentCreated; #9445): one sheet for a space and a teacher.
public sealed class AddStudentSheetTests : FlowOSTestContext
{
    private const string Token = "11111111-1111-1111-1111-111111111111";

    private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
    private readonly ITeacherStudentInvitationClient _invitations = Substitute.For<ITeacherStudentInvitationClient>();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _actor = Guid.NewGuid();
    private Guid? _done = Guid.Empty;
    private int _closed;

    public AddStudentSheetTests()
    {
        Services.AddSingleton(_crm);
        Services.AddSingleton(_invitations);
        _crm.AddStudentAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call => new ClientDto(Guid.NewGuid(), call.ArgAt<string>(1), call.ArgAt<string?>(2) ?? string.Empty, call.ArgAt<string?>(3), call.ArgAt<string?>(4), "Active", GdprConsentGiven: true, IsErased: false));
        _crm.InviteClientAsStudentAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Token);
        _invitations.InviteAsync(Arg.Any<PlatformActorId>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Token);
        _invitations.GetPendingAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    [Fact]
    public async Task Space_SwitchOffByDefault_AddsTheRecordOnly_AndHandsTheNewPersonBack()
    {
        var cut = RenderSheet(space: true);
        Assert.Equal("false", cut.Find("[role=switch]").GetAttribute("aria-checked"));

        cut.Find("input[name=student-first-name]").Change("Olena");
        cut.Find("input[name=student-contact]").Change("olena@example.com");
        await PressPrimaryAsync(cut);

        await _crm.Received(1).AddStudentAsync(new TenantId(_tenant), "Olena", Arg.Is<string?>(l => string.IsNullOrEmpty(l)), Arg.Is<string?>("olena@example.com"), Arg.Is<string?>(p => p == null), Arg.Any<CancellationToken>());
        await _crm.DidNotReceiveWithAnyArgs().InviteClientAsStudentAsync(default, default, default);
        Assert.NotNull(_done);
        Assert.NotEqual(Guid.Empty, _done);
    }

    [Fact]
    public async Task Space_APhoneAloneIsEnough()
    {
        var cut = RenderSheet(space: true);

        cut.Find("input[name=student-first-name]").Change("Olena");
        cut.Find("input[name=student-contact]").Change("+380671234567");
        await PressPrimaryAsync(cut);

        await _crm.Received(1).AddStudentAsync(new TenantId(_tenant), "Olena", Arg.Any<string?>(), Arg.Is<string?>(e => e == null), Arg.Is<string?>("+380671234567"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Space_SwitchOn_AddsThenInvites_AndShowsLinkAndQr_ThenDoneHandsTheRecordBack()
    {
        var cut = RenderSheet(space: true);

        cut.Find("[role=switch]").Click();
        Assert.Equal("true", cut.Find("[role=switch]").GetAttribute("aria-checked"));
        cut.Find("input[name=student-first-name]").Change("Andrii");
        cut.Find("input[name=student-contact]").Change("andrii@example.com");
        await PressPrimaryAsync(cut);

        await _crm.Received(1).InviteClientAsStudentAsync(new TenantId(_tenant), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() =>
        {
            Assert.Contains($"/invite/{Token}", cut.Find("input.as-link").GetAttribute("value"));
            Assert.NotEmpty(cut.FindAll("svg.flow-qr-code"));
        });
        Assert.Equal(Guid.Empty, _done);

        await PressPrimaryAsync(cut);
        Assert.NotEqual(Guid.Empty, _done);
    }

    [Fact]
    public async Task TheInviteLinkCarriesThePublicOrigin_NotTheHostTheRequestArrivedOn()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Seo:BaseUrl"] = "https://flowos.example/" }).Build();
        Services.AddSingleton<IPublicOrigin>(new PublicOriginProvider(configuration));
        var cut = RenderSheet(space: true);

        cut.Find("[role=switch]").Click();
        cut.Find("input[name=student-first-name]").Change("Andrii");
        cut.Find("input[name=student-contact]").Change("andrii@example.com");
        await PressPrimaryAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal($"https://flowos.example/invite/{Token}", cut.Find("input.as-link").GetAttribute("value")));
        Assert.DoesNotContain("localhost", cut.Markup);
    }

    [Fact]
    public async Task Teacher_HasNoSwitch_AndAlwaysInvites()
    {
        var cut = RenderSheet(space: false);
        Assert.Empty(cut.FindAll("[role=switch]"));

        cut.Find("input[name=student-first-name]").Change("Ira");
        cut.Find("input[name=student-last-name]").Change("Sydorenko");
        cut.Find("input[name=student-contact]").Change("ira@example.com");
        await PressPrimaryAsync(cut);

        await _invitations.Received(1).InviteAsync(new PlatformActorId(_actor), "Ira Sydorenko", "ira@example.com", Arg.Any<CancellationToken>());
        await _crm.DidNotReceiveWithAnyArgs().AddStudentAsync(default, default!, default, default, default, default);
        cut.WaitForAssertion(() => Assert.Contains($"/invite/{Token}", cut.Find("input.as-link").GetAttribute("value")));
    }

    [Fact]
    public async Task ANameAndAContactAreRequired()
    {
        var cut = RenderSheet(space: true);

        await PressPrimaryAsync(cut);

        await _crm.DidNotReceiveWithAnyArgs().AddStudentAsync(default, default!, default, default, default, default);
        Assert.Equal(2, cut.FindAll("[role=alert]").Count);
    }

    [Fact]
    public void ThePrimaryKeyIsOnTheDock_NotInTheBody()
    {
        RenderSheet(space: true);

        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
    }

    [Fact]
    public void TheOldRouteRedirectsToTheRosterWithTheSheetOpen()
    {
        Render<CreateClientPage>();

        Assert.EndsWith("/me/feed?group=clients&add=true", Services.GetRequiredService<NavigationManager>().Uri);
    }

    private async Task PressPrimaryAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var key = Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSheet(bool space)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(FlowClaimTypes.PlatformActorId, _actor.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<AddStudentSheet>(sheet => sheet
                .Add(s => s.TenantId, space ? _tenant : null)
                .Add(s => s.OnDone, EventCallback.Factory.Create<Guid?>(this, id => { _done = id; }))
                .Add(s => s.OnClose, EventCallback.Factory.Create(this, () => { _closed++; }))));
    }
}
