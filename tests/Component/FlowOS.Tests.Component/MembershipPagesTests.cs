using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.Memberships;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using FlowOS.Web.Components;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class MembershipPagesTests : FlowOSTestContext
{
    private readonly FakeMembershipAdminClient _membershipClient = new();
    private readonly FakeCrmAdminClient _crmClient = new();

    public MembershipPagesTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<IMembershipAdminClient>(_membershipClient);
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
    }

    [Fact]
    public void Should_Render_Tenant_Scoped_Memberships_For_Selected_Client()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var otherClientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];
        _membershipClient.MembershipsByTenantAndClient[(tenantId, clientId)] =
        [
            new MembershipDto(
                Guid.NewGuid(),
                clientId,
                "10-class pass",
                8,
                "Active",
                DateTimeOffset.Parse("2026-06-06T09:00:00Z"),
                DateTimeOffset.Parse("2026-07-06T09:00:00Z"))
        ];
        _membershipClient.MembershipsByTenantAndClient[(otherTenantId, otherClientId)] =
        [
            new MembershipDto(
                Guid.NewGuid(),
                otherClientId,
                "Other tenant pass",
                3,
                "Active",
                DateTimeOffset.Parse("2026-06-06T09:00:00Z"),
                DateTimeOffset.Parse("2026-07-06T09:00:00Z"))
        ];

        var cut = RenderMembershipListPage(tenantId);
        SelectClientViaPicker(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("10-class pass", cut.Markup);
            Assert.DoesNotContain("Other tenant pass", cut.Markup);
            Assert.Equal(tenantId, _membershipClient.LastTenantId);
            Assert.Equal(clientId, _membershipClient.LastClientId);
        });
    }

    [Fact]
    public void ZeroMemberships_RendersFilledAssistEmptyState_NotABlankList()
    {
        // #2024 — the card-list div rendered a @foreach over zero items with no surrounding
        // check, i.e. a genuinely blank area once a client with no memberships was selected.
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];
        _membershipClient.MembershipsByTenantAndClient[(tenantId, clientId)] = [];

        var cut = RenderMembershipListPage(tenantId);
        SelectClientViaPicker(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-state-panel")));
        Assert.Empty(cut.FindAll(".ml-card-list"));
    }

    [Fact]
    public void Should_Create_Membership_For_Selected_Tenant_Client()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] =
        [
            new ClientDto(
                clientId,
                "Marta",
                "Doroshenko",
                "marta@example.com",
                null,
                "Active",
                GdprConsentGiven: true,
                IsErased: false)
        ];

        var cut = RenderCreateMembershipPage(tenantId);
        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();

        cut.WaitForAssertion(() => Assert.Contains("Marta Doroshenko", cut.Markup));
        cut.FindAll("button").First(b => b.TextContent.Contains("Select", StringComparison.OrdinalIgnoreCase)).Click();

        cut.Find("input[name=membership-plan-name]").Change("Founders pass");
        cut.Find("input[name=membership-visits]").Change("12");
        cut.Find("input[name=membership-valid-from]").Change("2026-06-06T09:00:00Z");
        cut.Find("input[name=membership-valid-until]").Change("2026-08-06T09:00:00Z");
        // Save now lives in the contextual dock (#2065) — the form has no inline button. Fire the
        // dock's Save action; the WaitForAssertion below polls until the create completes.
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Founders pass", _membershipClient.CreatedPlanName);
            Assert.Contains("Membership", cut.Markup);
            Assert.Equal(tenantId, _membershipClient.LastTenantId);
            Assert.Equal(clientId, _membershipClient.CreatedClientId);
            Assert.Equal(12, _membershipClient.CreatedVisits);
        });
    }

    [Fact]
    public void Should_Create_Unlimited_Membership_HidingVisitsField()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];

        var cut = RenderCreateMembershipPage(tenantId);
        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains("Marta Doroshenko", cut.Markup));
        cut.FindAll("button").First(b => b.TextContent.Contains("Select", StringComparison.OrdinalIgnoreCase)).Click();

        cut.Find("input[name=membership-plan-name]").Change("Unlimited monthly");
        // Count-based by default → the visits field is present.
        Assert.NotEmpty(cut.FindAll("input[name=membership-visits]"));

        // Flip the «Type» segmented toggle to «Unlimited» — the visits field disappears.
        cut.FindAll("button").First(b => b.TextContent.Contains("Unlimited", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("input[name=membership-visits]")));

        cut.Find("input[name=membership-valid-from]").Change("2026-06-06T09:00:00Z");
        cut.Find("input[name=membership-valid-until]").Change("2026-08-06T09:00:00Z");
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave());

        cut.WaitForAssertion(() =>
        {
            Assert.True(_membershipClient.CreatedIsUnlimited);
            Assert.Equal(0, _membershipClient.CreatedVisits);
            Assert.Equal(clientId, _membershipClient.CreatedClientId);
        });
    }

    [Fact]
    public async Task Should_Suspend_Membership_With_Reason_For_Current_Tenant()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var membership = new MembershipDto(
            membershipId,
            clientId,
            "Unlimited monthly",
            99,
            "Active",
            DateTimeOffset.Parse("2026-06-06T09:00:00Z"),
            DateTimeOffset.Parse("2026-07-06T09:00:00Z"));
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];
        _membershipClient.MembershipsByTenantAndClient[(tenantId, clientId)] = [membership];

        var cut = RenderMembershipListPage(tenantId);
        SelectClientViaPicker(cut);

        // MembershipListPage renders each membership in a FlowCard; invoke OnOpen directly
        // to trigger SelectMembershipAsync → NavigateTo("?id=...") → bUnit updates
        // [SupplyParameterFromQuery] Id → OnParametersSetAsync sets _selectedMembership.
        cut.WaitForAssertion(() => Assert.Contains("Unlimited monthly", cut.Markup));
        var card = cut.FindComponent<FlowCard>();
        await cut.InvokeAsync(() => card.Instance.OnOpen.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Suspend", StringComparison.OrdinalIgnoreCase)));
        cut.FindAll("button").First(b => b.TextContent.Contains("Suspend", StringComparison.OrdinalIgnoreCase)).Click();
        cut.FindAll("input").Single(i => i.GetAttribute("name") == "suspend-reason").Change("client.request");
        cut.FindAll("button").First(b => b.TextContent.Contains("Confirm suspend", StringComparison.OrdinalIgnoreCase)).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("suspended", cut.Markup, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(tenantId, _membershipClient.LastTenantId);
            Assert.Equal(membershipId, _membershipClient.SuspendedMembershipId);
            Assert.Equal("client.request", _membershipClient.SuspendedReasonCode);
        });
    }

    // #2042 §0 — the inspector detail renders as line-detail on tone (.flow-detail-list), never wrapped
    // in a bordered .flow-panel box (that plate is reserved for dock / FlowPlate / Guide).
    [Fact]
    public async Task MembershipInspector_Detail_IsLineDetailOnTone_NoPanelBox()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var membership = new MembershipDto(
            membershipId,
            clientId,
            "Unlimited monthly",
            99,
            "Active",
            DateTimeOffset.Parse("2026-06-06T09:00:00Z"),
            DateTimeOffset.Parse("2026-07-06T09:00:00Z"));
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];
        _membershipClient.MembershipsByTenantAndClient[(tenantId, clientId)] = [membership];

        var cut = RenderMembershipListPage(tenantId);
        SelectClientViaPicker(cut);

        cut.WaitForAssertion(() => Assert.Contains("Unlimited monthly", cut.Markup));
        var card = cut.FindComponent<FlowCard>();
        await cut.InvokeAsync(() => card.Instance.OnOpen.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-detail-list")));
        // Walk to the nearest enclosing <section> (robust to any intermediate wrapper) and assert the
        // inspector detail is not re-boxed in the reserved .flow-panel plate (§0).
        var section = cut.Find(".flow-detail-list").Closest("section");
        Assert.NotNull(section);
        Assert.DoesNotContain("flow-panel", section!.GetAttribute("class") ?? string.Empty);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderMembershipListPage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MembershipListPage>());
    }

    // #2067 — arriving from a client's detail (/admin/memberships/new?clientId=…) pre-selects that
    // client instead of showing the empty search prompt (opening a membership "out of user context").
    [Fact]
    public void CreateMembership_PreselectsClient_FromClientIdQuery()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"admin/memberships/new?clientId={clientId}");
        var cut = RenderCreateMembershipPage(tenantId);

        // Marta (the seeded client) is pre-selected from the query — her name fills the picker.
        cut.WaitForAssertion(() => Assert.Contains("Marta", cut.Markup));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCreateMembershipPage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateMembershipPage>());
    }

    // ── Edit mode (#1414) ────────────────────────────────────────────────

    [Fact]
    public void Edit_PreFills_Fields_FromLoadedMembership_HidesClientPicker()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _membershipClient.MembershipForEdit = new MembershipEditDto(
            id, "10-class pass", 8, false,
            DateTimeOffset.Parse("2026-06-06T09:00:00Z"), DateTimeOffset.Parse("2026-07-06T09:00:00Z"), "Active");

        var cut = RenderEditMembershipPage(tenantId, id);

        cut.WaitForAssertion(() =>
            Assert.Equal("10-class pass", cut.Find("input[name=membership-plan-name]").GetAttribute("value")));
        Assert.Equal("8", cut.Find("input[name=membership-visits]").GetAttribute("value"));
        // The client-picker search row is create-only — an existing membership's client is fixed.
        Assert.Empty(cut.FindAll("input[name=membership-client-search]"));
    }

    [Fact]
    public void Edit_Save_Calls_UpdateMembership_WithEditedFields()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _membershipClient.MembershipForEdit = new MembershipEditDto(
            id, "10-class pass", 8, false,
            DateTimeOffset.Parse("2026-06-06T09:00:00Z"), DateTimeOffset.Parse("2026-07-06T09:00:00Z"), "Active");

        var cut = RenderEditMembershipPage(tenantId, id);
        cut.WaitForAssertion(() =>
            Assert.Equal("10-class pass", cut.Find("input[name=membership-plan-name]").GetAttribute("value")));

        cut.Find("input[name=membership-plan-name]").Change("20-class pass");
        cut.Find("input[name=membership-visits]").Change("20");
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave());

        cut.WaitForAssertion(() =>
        {
            Assert.True(_membershipClient.UpdateCalled);
            Assert.False(_membershipClient.CreateCalled);
            Assert.Equal(id, _membershipClient.LastUpdateMembershipId);
            Assert.Equal("20-class pass", _membershipClient.LastUpdatePlanName);
            Assert.Equal(20, _membershipClient.LastUpdateVisits);
        });
    }

    [Fact]
    public async Task Edit_DeleteKey_Confirm_Calls_SuspendMembership()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _membershipClient.MembershipForEdit = new MembershipEditDto(
            id, "10-class pass", 8, false,
            DateTimeOffset.Parse("2026-06-06T09:00:00Z"), DateTimeOffset.Parse("2026-07-06T09:00:00Z"), "Active");

        var cut = RenderEditMembershipPage(tenantId, id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        var danger = dock.Current!.Keys!.First(k => k.Kind == DockKeyKind.Danger);
        await cut.InvokeAsync(() => danger.OnClick());

        Assert.Null(_membershipClient.SuspendedMembershipId);   // first press only opens the confirm

        cut.FindAll("button").First(b => b.TextContent.Contains("Confirm suspend", StringComparison.OrdinalIgnoreCase)).Click();

        cut.WaitForAssertion(() => Assert.Equal(id, _membershipClient.SuspendedMembershipId));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEditMembershipPage(Guid tenantId, Guid membershipId)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"admin/memberships/{membershipId}/edit");

        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateMembershipPage>(child => child.Add(p => p.MembershipId, membershipId)));
    }

    private static ClientDto SeedClient(Guid clientId) =>
        new(clientId, "Marta", "Doroshenko", "marta@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);

    // Drive the FlowClientPicker: run a search, then select the (only) returned client.
    private static void SelectClientViaPicker(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains("Marta Doroshenko", cut.Markup));
        cut.FindAll("button").First(b => b.TextContent.Contains("Select", StringComparison.OrdinalIgnoreCase)).Click();
    }

    private static ClaimsPrincipal BuildUser(Guid tenantId) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Receptionist"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));

    private sealed class FakeMembershipAdminClient : IMembershipAdminClient
    {
        public Dictionary<(Guid TenantId, Guid ClientId), IReadOnlyList<MembershipDto>> MembershipsByTenantAndClient { get; } = [];

        public Guid? LastTenantId { get; private set; }
        public Guid? LastClientId { get; private set; }
        public Guid? CreatedClientId { get; private set; }
        public string CreatedPlanName { get; private set; } = string.Empty;
        public int CreatedVisits { get; private set; }
        public bool CreatedIsUnlimited { get; private set; }
        public bool CreateCalled { get; private set; }
        public Guid? SuspendedMembershipId { get; private set; }
        public string SuspendedReasonCode { get; private set; } = string.Empty;

        public MembershipEditDto? MembershipForEdit { get; set; }
        public bool UpdateCalled { get; private set; }
        public Guid? LastUpdateMembershipId { get; private set; }
        public string LastUpdatePlanName { get; private set; } = string.Empty;
        public int LastUpdateVisits { get; private set; }
        public bool LastUpdateIsUnlimited { get; private set; }

        public Task<MembershipEditDto?> GetMembershipForEditAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            return Task.FromResult(MembershipForEdit);
        }

        public Task<MembershipDto> UpdateMembershipAsync(
            TenantId tenantId,
            Guid membershipId,
            string planName,
            int visits,
            bool isUnlimited,
            DateTimeOffset validFrom,
            DateTimeOffset validUntil,
            CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            UpdateCalled = true;
            LastUpdateMembershipId = membershipId;
            LastUpdatePlanName = planName;
            LastUpdateVisits = visits;
            LastUpdateIsUnlimited = isUnlimited;
            return Task.FromResult(new MembershipDto(membershipId, Guid.NewGuid(), planName, visits, "Active", validFrom, validUntil));
        }

        public Task<PagedResult<MembershipDto>> GetClientMembershipsAsync(
            TenantId tenantId,
            Guid clientId,
            int page,
            int pageSize,
            CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            LastClientId = clientId;
            MembershipsByTenantAndClient.TryGetValue((tenantId.Value, clientId), out var memberships);
            memberships ??= [];
            return Task.FromResult(new PagedResult<MembershipDto>(memberships, memberships.Count, page, pageSize));
        }

        public Task<MembershipDto> CreateMembershipAsync(
            TenantId tenantId,
            Guid clientId,
            string planName,
            int visits,
            DateTimeOffset validFrom,
            DateTimeOffset validUntil,
            bool isUnlimited,
            CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            CreatedClientId = clientId;
            CreatedPlanName = planName;
            CreatedVisits = visits;
            CreatedIsUnlimited = isUnlimited;
            CreateCalled = true;
            return Task.FromResult(new MembershipDto(Guid.NewGuid(), clientId, planName, visits, "Active", validFrom, validUntil));
        }

        public Task<MembershipDto> SuspendMembershipAsync(
            TenantId tenantId,
            Guid membershipId,
            string reasonCode,
            CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            SuspendedMembershipId = membershipId;
            SuspendedReasonCode = reasonCode;

            var membership = MembershipsByTenantAndClient.Values
                .SelectMany(m => m)
                .Single(m => m.Id == membershipId);

            return Task.FromResult(membership with { Status = "Suspended" });
        }
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public Dictionary<Guid, IReadOnlyList<ClientDto>> ClientsByTenant { get; } = [];

        public Task<PagedResult<ClientDto>> SearchClientsAsync(
            TenantId tenantId,
            string? searchTerm,
            int page,
            int pageSize,
            CancellationToken cancellationToken)
        {
            ClientsByTenant.TryGetValue(tenantId.Value, out var clients);
            clients ??= [];
            return Task.FromResult(new PagedResult<ClientDto>(clients, clients.Count, page, pageSize));
        }

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult(ClientsByTenant.TryGetValue(tenantId.Value, out var clients)
                ? clients.FirstOrDefault(c => c.Id == clientId)
                : null);

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Card reads are not used by this test.");

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException("Create mutation is not used by this test.");

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException("Update mutation is not used by this test.");

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Inactivate mutation is not used by this test.");

        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException("Note mutation is not used by this test.");
    }
}
