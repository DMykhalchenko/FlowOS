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
            Assert.NotEmpty(cut.FindAll("svg.flow-qr-code"));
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

        cut.WaitForAssertion(() => Assert.Contains("https://flowos.example/invite/", cut.Find(".as-qr").GetAttribute("data-invite-link")));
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
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("svg.flow-qr-code")));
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
    public void TheKeysAreTheSheetsFoot_WithNoBackKey_AndNoPlate()
    {
        var cut = RenderSheet(space: true);

        var keys = cut.FindAll(".fpa .ar-key");
        Assert.Single(keys);
        Assert.Contains("ar-key--main", keys[0].ClassList);
        Assert.Empty(cut.FindAll(".as-foot .flow-plate, .as-foot [data-dock-role=exit]"));
    }

    [Fact]
    public async Task TheCreatedStateSaysItIsReady_WithTheQrTheMaskedLink_AndTheShareKeys()
    {
        var cut = RenderSheet(space: true);

        cut.Find("[role=switch]").Click();
        cut.Find("input[name=student-first-name]").Change("Olena");
        cut.Find("input[name=student-contact]").Change("+380671234567");
        await PressPrimaryAsync(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("svg.flow-qr-code")));
        Assert.Empty(cut.FindAll("input.as-link, .as-body input"));
        Assert.Equal("Olena · +380 67 ••• 67", cut.Find("[data-testid=add-student-link]").TextContent);
        Assert.Equal(["SMS", "Share", "Copy", "Done"], cut.FindAll(".fpa .ar-key").Select(k => k.GetAttribute("aria-label")!).ToArray());
    }

    [Fact]
    public async Task TheCreatedStateOffersEmailInsteadOfSms_WhenAnEmailWasGiven()
    {
        var cut = RenderSheet(space: true);

        cut.Find("[role=switch]").Click();
        cut.Find("input[name=student-first-name]").Change("Olena");
        cut.Find("input[name=student-contact]").Change("olena@example.com");
        await PressPrimaryAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal("Email", cut.FindAll(".fpa .ar-key")[0].GetAttribute("aria-label")));
        Assert.Equal("Olena · olena@•••", cut.Find("[data-testid=add-student-link]").TextContent);
    }

    [Fact]
    public void TheOldRouteRedirectsToTheRosterWithTheSheetOpen()
    {
        Render<CreateClientPage>();

        Assert.EndsWith("/me/feed?group=clients&add=true", Services.GetRequiredService<NavigationManager>().Uri);
    }

    private async Task PressPrimaryAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        await cut.InvokeAsync(() => cut.Find(".fpa .ar-key--main").Click());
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
            .AddChildContent(builder =>
            {
                builder.OpenComponent<AddStudentSheet>(0);
                builder.AddAttribute(1, nameof(AddStudentSheet.TenantId), space ? _tenant : null);
                builder.AddAttribute(2, nameof(AddStudentSheet.OnDone), EventCallback.Factory.Create<Guid?>(this, id => { _done = id; }));
                builder.CloseComponent();
                builder.OpenComponent<FlowPanelActions>(3);
                builder.CloseComponent();
            }));
    }
}
