// SPDX-License-Identifier: Apache-2.0
using System.Linq;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6186 — CanSaveEdit unconditionally required a non-blank email, so a phone-only client (or one with
// no display name yet — Client.CreateLinked's fallback-name case) could never be renamed: the Save
// (Zberegty) dock key stayed disabled no matter what the host typed. Client.UpdateProfile's own guard
// (INV-CRM-003, DEC-133/#5894) only requires EITHER an email OR a phone — this pins the dock key to
// that same rule rather than a stricter one invented on the screen.
public sealed class ClientDetailTests : FlowOSTestContext
{
    private readonly FakeCrmAdminClient _crmClient = new();

    public ClientDetailTests()
    {
        Services.AddScoped<ICrmAdminClient>(_ => _crmClient);
        Services.AddSingleton<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>(new SignedInOwner());
    }

    // DEC-271 / D25-S4: the note belongs to the owner and the administrators; the host asks the space's authority and draws nothing for anyone else.
    [Fact]
    public void TheNote_IsDrawn_ForTheOwnerOrAnAdministrator()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: "+380501234567");

        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, Guid.NewGuid()));

        Assert.NotEmpty(cut.FindAll(".cc-note"));
    }

    [Fact]
    public void TheNote_IsNotDrawn_ForAnyoneElse()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: "+380501234567");
        Services.AddScoped<IClientNoteAccess, DenyingNoteAccess>();

        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, Guid.NewGuid()));

        Assert.Empty(cut.FindAll(".cc-note"));
    }

    // #13873 (board StudentCardVisits) — «Відвідування ›» opens the list of this person's classes in the space, over the card; closing it leaves the card.
    [Fact]
    public void TheVisitsRow_OpensTheListOfTheClassesInTheSpace()
    {
        var clientId = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var slot = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: "+380501234567");
        _crmClient.Client = new ClientDto(clientId, "Олена", "К.", null, null, "Active", true, false);
        var visits = new ListedVisits(new(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 24), [new(slot, DateTimeOffset.UnixEpoch, "Evening flow", "Bright hall", false, FlowOS.Web.People.StudentVisitOutcome.Came)]);
        Services.AddScoped<IClientVisitsClient>(_ => visits);
        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, tenant));
        Assert.Empty(cut.FindAll("[data-testid=student-visits-sub]"));

        cut.Find("button[data-row=visits]").Click();

        cut.WaitForAssertion(() => Assert.Equal($"/me/event/{slot}", cut.Find("[data-testid=student-visit]").GetAttribute("href")));
        Assert.Equal("Олена К. · 24 classes in the space", cut.Find("[data-testid=student-visits-sub]").TextContent);
        Assert.Equal((new TenantId(tenant), clientId), visits.Asked);

        cut.Find(".svs-back button").Click();

        Assert.Empty(cut.FindAll("[data-testid=student-visits-sub]"));
        Assert.NotEmpty(cut.FindAll("[data-row=visits]"));
    }

    private sealed class ListedVisits(ClientVisitSummary summary, IReadOnlyList<FlowOS.Web.People.StudentVisit> visits) : IClientVisitsClient
    {
        public (TenantId Tenant, Guid Client)? Asked { get; private set; }

        public Task<IReadOnlyDictionary<Guid, ClientVisitSummary>> GetSummariesAsync(TenantId tenantId, IReadOnlyCollection<ClientDto> clients, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<Guid, ClientVisitSummary>>(clients.ToDictionary(c => c.Id, _ => summary));

        public Task<IReadOnlyList<FlowOS.Web.People.StudentVisit>> GetVisitsAsync(TenantId tenantId, ClientDto client, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Asked = (tenantId, client.Id);
            return Task.FromResult(visits);
        }
    }

    private sealed class DenyingNoteAccess : IClientNoteAccess
    {
        public Task<bool> CanAccessAsync(TenantId space, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? viewer, CancellationToken cancellationToken)
            => Task.FromResult(false);
    }

    [Fact]
    public void SaveKey_IsEnabled_ForAPhoneOnlyClientWithNoEmail()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: "+380501234567");

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        EnterEditMode(cut);

        var saveKey = Services.GetRequiredService<ShellDockState>().AllKeys()
            .Single(k => k.IconName == "save");
        Assert.True(saveKey.Enabled);
    }

    [Fact]
    public void SaveKey_IsDisabled_WhenNeitherEmailNorPhoneIsSet()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: null);

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        EnterEditMode(cut);

        var saveKey = Services.GetRequiredService<ShellDockState>().AllKeys()
            .Single(k => k.IconName == "save");
        Assert.False(saveKey.Enabled);
    }

    // #14178 — the key was built once, when the step opened, and never heard what was typed after.
    [Fact]
    public void SaveKey_FollowsWhatIsTyped()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: null);
        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, Guid.NewGuid()));
        EnterEditMode(cut);
        Assert.False(SaveKeyEnabled());

        cut.Find("[name=cd-phone]").Change("+380501234567");
        Assert.True(SaveKeyEnabled());

        cut.Find("[name=cd-last]").Change("");
        Assert.False(SaveKeyEnabled());
    }

    // #14178 — a card made from a phone number: the number stands as the name and there is no last name.
    [Fact]
    public async Task ACardNamedByItsNumber_IsRenamedWithAFirstNameAlone()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: null) with { FirstName = "+380501234567", LastName = "", IsLinked = true };
        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, Guid.NewGuid()));
        EnterEditMode(cut);

        cut.Find("[name=cd-first]").Change("Олена");
        var save = Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == "save");
        Assert.True(save.Enabled);
        await cut.InvokeAsync(() => save.OnClick.InvokeAsync());

        Assert.Equal(("Олена", ""), _crmClient.Saved);
    }

    private bool SaveKeyEnabled() => Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == "save").Enabled;

    // D52-K1 (#9483 layer 6) — the card's keys are the foot, drawn from the dock: «Назад» (not a key of the row), then «Запросити» where «Написати» would stand for a
    // client with no account, «Подзвонити» when there is a number, «Ще» before «Записати» (owner 04.11), the main one last.
    [Fact]
    public void TheDock_IsInviteCallBookWithBookAsTheMainKey()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: "+380501234567");

        Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.OnBookClick, Microsoft.AspNetCore.Components.EventCallback.Empty));

        var keys = Services.GetRequiredService<ShellDockState>().AllKeys();
        Assert.Equal(["back-arrow", "send", "phone", "more", "schedule"], keys.Select(k => k.IconName));
        Assert.Equal(DockKeyKind.Primary, keys.Single(k => k.IconName == "schedule").Kind);
        Assert.Equal(1, keys.Count(k => k.Kind == DockKeyKind.Primary));
    }

    [Fact]
    public void TheDock_HasNoCallKey_WithoutANumber()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null);

        Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        Assert.Equal(["back-arrow", "send", "more"], Services.GetRequiredService<ShellDockState>().AllKeys().Select(k => k.IconName));
    }

    [Fact]
    public void TheMoreKey_HoldsTheRestOfTheActionsAsAMenu_AndPickingOneCallsTheHost()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null);

        var paid = 0;
        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.OnBookClick, Microsoft.AspNetCore.Components.EventCallback.Empty)
            .Add(c => c.OnPaymentClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => paid++)));

        Assert.Equal(["back-arrow", "send", "more", "schedule"], Services.GetRequiredService<ShellDockState>().AllKeys().Select(k => k.IconName));

        var menu = Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == "more").Menu;

        Assert.NotNull(menu);
        Assert.Equal(["client-more-payment", "client-more-membership"], menu.Select(i => i.TestId));
        Assert.Equal(["cash", "card"], menu.Select(i => i.IconName));

        cut.InvokeAsync(() => menu[0].OnClick.InvokeAsync());
        Assert.Equal(1, paid);
    }

    // #7486 layer 9 (D52-X15, board StudentCardMore): «Обʼєднати картки» is the last row of «Ще», for the owner and the administrators.
    [Fact]
    public void TheMergeRow_IsTheLastOfMore_ForTheOwner_AndOpensTheHostsSheet()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null);

        var merging = 0;
        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.OnPaymentClick, Microsoft.AspNetCore.Components.EventCallback.Empty)
            .Add(c => c.OnMergeClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => merging++)));

        var menu = Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == "more").Menu!;
        Assert.Equal(["client-more-payment", "client-more-membership", "client-more-merge"], menu.Select(i => i.TestId));
        Assert.Equal("merge", menu[^1].IconName);

        cut.InvokeAsync(() => menu[^1].OnClick.InvokeAsync());
        Assert.Equal(1, merging);
    }

    [Fact]
    public void TheMergeRow_IsAbsent_ForAnyoneButTheOwnerAndTheAdministrators()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null);
        Services.AddScoped<IClientNoteAccess, DenyingNoteAccess>();

        Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.OnMergeClick, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => { })));

        var menu = Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == "more").Menu!;
        Assert.Contains(menu, i => i.TestId == "client-more-membership");
        Assert.DoesNotContain(menu, i => i.TestId == "client-more-merge");
    }

    [Fact]
    public void TheBookKey_IsAbsent_WhenTheHostWiredNoBooking()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null) with { IsLinked = true };

        Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        Assert.Equal(["back-arrow", "more"], Services.GetRequiredService<ShellDockState>().AllKeys().Select(k => k.IconName));
    }

    [Fact]
    public void TheEditStep_OwnsTheDock_CancelAndSave()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null);

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));
        EnterEditMode(cut);

        Assert.Equal(["close", "save"], Services.GetRequiredService<ShellDockState>().AllKeys().Select(k => k.IconName));
    }

    [Theory]
    [InlineData("Inactive", true, false)]
    [InlineData("Active", false, true)]
    [InlineData("Blocked", false, false)]
    public void TheEditStep_EndsInTheActivateRow_OnlyForAnInactiveClient_AndTheDeactivateRowOnlyForAnActiveOne(string status, bool restore, bool deactivate)
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null, status: status);

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));
        EnterEditMode(cut);

        Assert.Equal(restore, cut.FindAll(".cd-row-restore").Count == 1);
        Assert.Equal(deactivate, cut.FindAll(".cd-row-danger").Count == 1);
    }

    [Fact]
    public void TheActivateRow_RestoresTheClient_AndTheStepNowOffersDeactivate()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null, status: "Inactive");

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));
        EnterEditMode(cut);
        cut.Find(".cd-row-restore").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _crmClient.ReactivateCalls);
            Assert.Empty(cut.FindAll(".cd-row-restore"));
        });
    }

    [Fact]
    public void TheDeactivateRow_OnlyOpensTheConfirmation_TheDangerKeyFiresIt_AndCancelGoesBackToTheEditStep()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null);
        var dock = Services.GetRequiredService<ShellDockState>();

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));
        EnterEditMode(cut);
        cut.Find(".cd-row-danger").Click();

        Assert.Equal(0, _crmClient.InactivateCalls);
        var keys = dock.AllKeys();
        Assert.Equal([("back-arrow", DockKeyKind.Default), ("cancel", DockKeyKind.Danger)], keys.Select(k => (k.IconName, k.Kind)));

        cut.InvokeAsync(() => keys.Single(k => k.IconName == "back-arrow").OnClick.InvokeAsync());
        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".cd-row-danger"));
            Assert.Equal(["close", "save"], dock.AllKeys().Select(k => k.IconName));
        });

        cut.Find(".cd-row-danger").Click();
        cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Kind == DockKeyKind.Danger).OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Equal(1, _crmClient.InactivateCalls));
    }

    [Fact]
    public void AClientWithNoAccount_GetsInviteWhereWriteStands_AndALinkedOneGetsWrite()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        var unlinked = Guid.NewGuid();
        _crmClient.Card = MakeCard(unlinked, email: "a@example.com", phone: null);
        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, unlinked)
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.OnMessageClick, Microsoft.AspNetCore.Components.EventCallback.Empty));

        var invite = dock.AllKeys().Single(k => k.IconName == "send");
        Assert.Contains("FlowOS", invite.Label);
        Assert.DoesNotContain("mail", dock.AllKeys().Select(k => k.IconName));
        cut.InvokeAsync(() => invite.OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Equal(1, _crmClient.InviteCalls));

        var linked = Guid.NewGuid();
        _crmClient.Card = MakeCard(linked, email: "a@example.com", phone: null) with { IsLinked = true };
        Render<ClientDetail>(p => p
            .Add(c => c.ClientId, linked)
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.OnMessageClick, Microsoft.AspNetCore.Components.EventCallback.Empty));

        Assert.DoesNotContain("send", dock.AllKeys().Select(k => k.IconName));
        Assert.DoesNotContain("FlowOS", dock.AllKeys().Single(k => k.IconName == "mail").Label);
    }

    [Fact]
    public void TheEditLink_IsAbsent_OnAnErasedClient()
    {
        var clientId = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: "a@example.com", phone: null) with { IsErased = true };

        var cut = Render<ClientDetail>(p => p
            .Add(c => c.ClientId, clientId)
            .Add(c => c.TenantId, Guid.NewGuid()));

        Assert.Empty(cut.FindAll(".cc-edit-link"));
    }

    // D52-V3 (boards StudentCardAsk, StudentCardAsked, StudentCardAskDeclined): «Попросити контакти» is a key of the dock while nothing has been asked; once asked it leaves and the body says «запит надіслано» / «запит відхилено».
    private (Guid Student, FlowOS.Web.Relationships.IContactAskClient Ask) SetUpAskable(FlowOS.Modules.Relationships.Application.Queries.ContactAskState state, bool flagOn = true)
    {
        var clientId = Guid.NewGuid();
        var student = Guid.NewGuid();
        _crmClient.Card = MakeCard(clientId, email: null, phone: null) with { IsLinked = true };
        _crmClient.Client = new ClientDto(clientId, "Олена", "К.", null, null, "Active", true, false, LinkedActorId: student);
        var ask = NSubstitute.Substitute.For<FlowOS.Web.Relationships.IContactAskClient>();
        NSubstitute.SubstituteExtensions.Returns(
            ask.GetStateForSpaceAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), NSubstitute.Arg.Any<TenantId>(), NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), NSubstitute.Arg.Any<CancellationToken>()),
            Task.FromResult(state));
        Services.AddSingleton(ask);
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(flagOn
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.AccountSpaceContactSharing)
            : new OffReleaseFlagGate());
        Services.AddSingleton<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>(new SignedInViewer(Guid.NewGuid()));
        return (clientId, ask);
    }

    [Fact]
    public void TheAskKey_StandsInTheDock_WhileNothingHasBeenAsked_AndSendsAtOnceWithNoReason()
    {
        var (clientId, ask) = SetUpAskable(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.None);

        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, Guid.NewGuid()));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == "Попросити контакти" || k.Label == "Ask for contacts"));
        Assert.Empty(cut.FindAll("[data-row=contacts]"));

        cut.InvokeAsync(() => dock.AllKeys().Single(k => k.Label is "Попросити контакти" or "Ask for contacts").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => NSubstitute.SubstituteExtensions.Received(ask, 1).SendForSpaceAsync(
            NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), NSubstitute.Arg.Any<TenantId>(), NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), null, NSubstitute.Arg.Any<CancellationToken>()));
    }

    [Theory]
    [InlineData(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.Sent, "запит надіслано", "request sent")]
    [InlineData(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.Declined, "запит відхилено", "request declined")]
    public void AfterTheAsk_TheKeyIsGone_AndTheBodyReadsContactsWithTheState(FlowOS.Modules.Relationships.Application.Queries.ContactAskState state, string uk, string en)
    {
        var (clientId, _) = SetUpAskable(state);

        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Contains(cut.Find("[data-row=contacts] .cc-row-main").TextContent, new[] { uk, en }));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label is "Попросити контакти" or "Ask for contacts");
    }

    // D52-V3 / D52-X7a (board StudentCardAskExpired): an ask nobody answered for 30 days reads «запит без відповіді» and the key is back, so the space can ask again.
    [Fact]
    public void AfterAnAskNobodyAnswered_TheBodySaysSo_AndTheAskKeyIsBack()
    {
        var (clientId, _) = SetUpAskable(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.Expired);

        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Contains(cut.Find("[data-row=contacts] .cc-row-main").TextContent, new[] { "запит без відповіді", "no answer to the request" }));
        Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label is "Попросити контакти" or "Ask for contacts");
    }

    [Fact]
    public void WithTheFlagOff_ThereIsNoAskKeyAndNoRow()
    {
        var (clientId, _) = SetUpAskable(FlowOS.Modules.Relationships.Application.Queries.ContactAskState.Sent, flagOn: false);

        var cut = Render<ClientDetail>(p => p.Add(c => c.ClientId, clientId).Add(c => c.TenantId, Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cc-name")));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label is "Попросити контакти" or "Ask for contacts");
    }

    private sealed class SignedInViewer(Guid actor) : Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider
    {
        public override Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new Microsoft.AspNetCore.Components.Authorization.AuthenticationState(new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(FlowClaimTypes.PlatformActorId, actor.ToString())], "test"))));
    }

    private static void EnterEditMode(Bunit.IRenderedComponent<ClientDetail> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cc-edit-link")));
        cut.Find(".cc-edit-link").Click();
    }

    private static ClientCardModel MakeCard(Guid id, string? email, string? phone, string status = "Active") => new(
        Id: id,
        FirstName: "Олена",
        LastName: "К.",
        Email: email,
        Phone: phone,
        Status: status,
        IsErased: false,
        IsLinked: false,
        IsEmailConfirmed: false,
        IsPhoneVerified: null,
        IsTelegramConnected: false,
        PrivateNote: null,
        TotalBookings: 0,
        ConfirmedBookings: 0,
        LastSeenAt: null,
        UsableMemberships: Array.Empty<MembershipDto>(),
        RecentActivity: Array.Empty<BookingDto>());

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public ClientCardModel? Card { get; set; }
        public (string First, string Last)? Saved { get; private set; }

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult(Card);

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
        {
            Saved = (firstName, lastName);
            return Task.FromResult(new ClientDto(clientId, firstName, lastName, null, phone, "Active", true, false));
        }

        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException("Search is not exercised by this test.");

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public ClientDto? Client { get; set; }

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Client is { } client ? Task.FromResult<ClientDto?>(client) : throw new NotSupportedException("Not exercised by this test.");

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public int InactivateCalls { get; private set; }

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            InactivateCalls++;
            Card = Card! with { Status = "Inactive" };
            return Task.FromResult(new ClientDto(clientId, Card.FirstName, Card.LastName, Card.Email, Card.Phone, "Inactive", true, false));
        }

        public int ReactivateCalls { get; private set; }

        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            ReactivateCalls++;
            Card = Card! with { Status = "Active" };
            return Task.FromResult(new ClientDto(clientId, Card.FirstName, Card.LastName, Card.Email, Card.Phone, "Active", true, false));
        }

        public Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public int InviteCalls { get; private set; }

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            InviteCalls++;
            return Task.FromResult("token");
        }

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Not exercised by this test.");
    }
}
