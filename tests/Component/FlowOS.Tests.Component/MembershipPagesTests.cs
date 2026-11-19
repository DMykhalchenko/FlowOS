using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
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

// #2529 — the MembershipListPage tests are gone with the page: /admin/memberships folded into the
// «Абонементи» feed cell and the route is now a redirect. What they asserted (a client-gated list, its
// empty state, the Inspector's suspend-with-reason) has moved: the cell is covered by
// MembershipsFeedSourceTests, and the suspend path by MembershipDetail's dock. The CREATE/EDIT form tests
// below stay — a form is not folded (page-canon §6).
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
        PickClient(cut, "Marta Doroshenko");

        cut.Find("input[name=membership-plan-name]").Change("Founders pass");
        cut.Find("input[name=membership-visits]").Change("12");
        SetDate(cut, "membership-valid-from", "2026-06-06T09:00:00Z");
        SetDate(cut, "membership-valid-until", "2026-08-06T09:00:00Z");
        // Save now lives in the contextual dock (#2065) — the form has no inline button. Fire the
        // dock's Save action; the WaitForAssertion below polls until the create completes.
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Founders pass", _membershipClient.CreatedPlanName);
            Assert.Equal(tenantId, _membershipClient.LastTenantId);
            Assert.Equal(clientId, _membershipClient.CreatedClientId);
            Assert.Equal(12, _membershipClient.CreatedVisits);

            // D52-C8 (#8849): back to the «Абонементи» cell with the new membership named for the highlight.
            Assert.EndsWith(
                $"/me/feed?group=memberships&created={_membershipClient.CreatedMembershipId}",
                Services.GetRequiredService<NavigationManager>().Uri);
        });
    }

    // D52-M2 (#9665, layer 4) — the live card at the right of «Новий абонемент»: it follows the fields, and says what is not chosen yet.
    [Fact]
    public void CreateMembership_LiveCard_FollowsTheFields_AndHasNoPriceRow()
    {
        var tenantId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] =
        [
            new ClientDto(Guid.NewGuid(), "Marta", "Doroshenko", "marta@example.com", null, "Active", GdprConsentGiven: true, IsErased: false)
        ];

        var cut = RenderCreateMembershipPage(tenantId);
        var card = () => cut.Find(".flow-create-summary").TextContent;
        Assert.Contains("New membership", card());
        Assert.Contains("not chosen yet", card());

        PickClient(cut, "Marta Doroshenko");
        cut.Find("input[name=membership-plan-name]").Change("Founders pass");
        cut.Find("input[name=membership-visits]").Change("12");
        SetDate(cut, "membership-valid-until", "2026-08-06T09:00:00Z");

        Assert.Contains("Marta Doroshenko", card());
        Assert.Contains("Founders pass", card());
        Assert.Contains("12", card());
        Assert.Contains("2026", card());
        Assert.DoesNotContain("Price", card());
    }

    [Fact]
    public void Should_Create_Unlimited_Membership_HidingVisitsField()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];

        var cut = RenderCreateMembershipPage(tenantId);
        PickClient(cut, "Marta Doroshenko");

        cut.Find("input[name=membership-plan-name]").Change("Unlimited monthly");
        // Count-based by default → the visits field is present.
        Assert.NotEmpty(cut.FindAll("input[name=membership-visits]"));

        // Flip the «Type» segmented toggle to «Unlimited» — the visits field disappears.
        cut.FindAll("button").First(b => b.TextContent.Contains("Unlimited", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("input[name=membership-visits]")));

        SetDate(cut, "membership-valid-from", "2026-06-06T09:00:00Z");
        SetDate(cut, "membership-valid-until", "2026-08-06T09:00:00Z");
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.True(_membershipClient.CreatedIsUnlimited);
            Assert.Equal(0, _membershipClient.CreatedVisits);
            Assert.Equal(clientId, _membershipClient.CreatedClientId);
        });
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

    // #6847 — the create form is one flat §4a panel like the other create forms: no inner section
    // headings, the client picked from the shared FlowClientPicker list (not a hand-rolled grid with a
    // boxed «Пошук» key), and validity dates without a time-of-day (a membership spans calendar days).
    [Fact]
    public void CreateMembership_IsFlat_WithSharedClientPicker_AndDateOnlyValidity()
    {
        var tenantId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(Guid.NewGuid())];

        var cut = RenderCreateMembershipPage(tenantId);

        Assert.Empty(cut.FindAll("form h2"));
        Assert.Single(cut.FindComponents<FlowClientPicker>());
        Assert.Empty(cut.FindComponents<FlowDataGrid<ClientDto>>());
        Assert.All(
            cut.FindComponents<FlowDateTimeField>().Where(f => f.Instance.Name?.StartsWith("membership-valid") == true),
            f => Assert.True(f.Instance.DateOnlyMode));
        Assert.DoesNotContain("(UTC)", cut.Markup);
    }

    // #6847 — the client is chosen through the shared FlowClientPicker: run its search, click the result row.
    private static void PickClient(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string clientName)
    {
        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains(clientName, cut.Markup));
        cut.FindAll(".fep-result").First(r => r.TextContent.Contains(clientName)).QuerySelector(".fep-result-btn")!.Click();
    }

    // #6847 — the validity dates are DateOnlyMode (calendar popup, no native input to .Change), so the
    // value is handed to the field the way its popup does.
    private static void SetDate(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string name, string value)
    {
        var field = cut.FindComponents<FlowDateTimeField>().First(f => f.Instance.Name == name);
        cut.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync(value)).GetAwaiter().GetResult();
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCreateMembershipPage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateMembershipPage>());
    }

    // #3077 — a one-day drop-in pass (validFrom == validUntil) must be creatable from the admin form.
    //
    // #3066 made this representable in the aggregate on purpose — «a drop-in day pass is an ordinary thing
    // to sell» — but the form kept the instant comparison `validUntil > validFrom` that #3066 had removed
    // from the domain, in BOTH the save-key gate and the save handler. So the domain accepted a window the
    // only surface that sells one refused to submit: fixed in the aggregate, unreachable from the product.
    //
    // Found by driving the live admin form, not by reading it. Every unit test stayed green throughout,
    // because they exercise the aggregate — which was already correct. Nothing below the UI was wrong.
    [Fact]
    public void CreateMembership_Accepts_SingleDayPass_WhenValidFromEqualsValidUntil()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];

        var cut = RenderCreateMembershipPage(tenantId);
        PickClient(cut, "Marta Doroshenko");

        cut.Find("input[name=membership-plan-name]").Change("Drop-in day pass");
        cut.Find("input[name=membership-visits]").Change("1");
        SetDate(cut, "membership-valid-from", "2026-08-20T00:00");
        SetDate(cut, "membership-valid-until", "2026-08-20T00:00");
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Drop-in day pass", _membershipClient.CreatedPlanName);
            Assert.Equal(clientId, _membershipClient.CreatedClientId);
            // The one day the pass covers reaches the domain as one day at both ends — not silently
            // widened by the UI to make the old guard pass.
            Assert.Equal(_membershipClient.CreatedValidFrom, _membershipClient.CreatedValidUntil);
            Assert.Equal(new DateTime(2026, 8, 20), _membershipClient.CreatedValidUntil.UtcDateTime.Date);
        });
    }

    // The other half of the same rule, and the reason the guard compares DATES rather than instants: the
    // aggregate normalises both ends to midnight before checking, so 10:00 → 08:00 on ONE day is a valid
    // single-day window there. An instant comparison in the form would reject it — a guard answering a
    // different question than the aggregate's can only drift away from it.
    [Fact]
    public void CreateMembership_Accepts_SameDayWindow_WhenUntilTimeIsEarlierThanFromTime()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];

        var cut = RenderCreateMembershipPage(tenantId);
        PickClient(cut, "Marta Doroshenko");

        cut.Find("input[name=membership-plan-name]").Change("Same-day window");
        cut.Find("input[name=membership-visits]").Change("1");
        SetDate(cut, "membership-valid-from", "2026-08-20T10:00");
        SetDate(cut, "membership-valid-until", "2026-08-20T08:00");
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("Same-day window", _membershipClient.CreatedPlanName));
    }

    // A window that ends on an EARLIER DAY is still invalid — the fix widens the rule by exactly one day,
    // it does not remove it. Without this, the two tests above would also pass if the guard were deleted.
    [Fact]
    public void CreateMembership_Rejects_WindowEndingOnAnEarlierDay()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];

        var cut = RenderCreateMembershipPage(tenantId);
        PickClient(cut, "Marta Doroshenko");

        cut.Find("input[name=membership-plan-name]").Change("Backwards window");
        cut.Find("input[name=membership-visits]").Change("1");
        SetDate(cut, "membership-valid-from", "2026-08-20T00:00");
        SetDate(cut, "membership-valid-until", "2026-08-19T00:00");
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        // No error message to assert on: the guard holds the dock's save key disabled, so OnSave never
        // runs and nothing is rendered to say why. The observable is that the create never happened —
        // which is exactly what fails if the guard is loosened past one day or removed outright.
        cut.WaitForAssertion(() => Assert.False(_membershipClient.CreateCalled));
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
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.True(_membershipClient.UpdateCalled);
            Assert.False(_membershipClient.CreateCalled);
            Assert.Equal(id, _membershipClient.LastUpdateMembershipId);
            Assert.Equal("20-class pass", _membershipClient.LastUpdatePlanName);
            Assert.Equal(20, _membershipClient.LastUpdateVisits);
        });
    }

    // #10732 (audit class К5) — a failed read of the membership is an error with a retry, never the form with default dates; the retry fills the form once the read works.
    [Fact]
    public void Edit_WhenTheReadFails_ShowsAnErrorWithARetry_AndNoForm_ThenTheRetryFillsTheForm()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _membershipClient.MembershipForEdit = new MembershipEditDto(
            id, "10-class pass", 8, false,
            DateTimeOffset.Parse("2026-06-06T09:00:00Z"), DateTimeOffset.Parse("2026-07-06T09:00:00Z"), "Active");
        _membershipClient.FailingReads = 1;

        var cut = RenderEditMembershipPage(tenantId, id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Empty(cut.FindAll("input[name=membership-plan-name]"));

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() =>
            Assert.Equal("10-class pass", cut.Find("input[name=membership-plan-name]").GetAttribute("value")));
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
        await cut.InvokeAsync(() => danger.OnClick.InvokeAsync());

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
        public DateTimeOffset CreatedValidFrom { get; private set; }
        public DateTimeOffset CreatedValidUntil { get; private set; }
        public Guid? CreatedMembershipId { get; private set; }
        public bool CreateCalled { get; private set; }
        public Guid? SuspendedMembershipId { get; private set; }
        public string SuspendedReasonCode { get; private set; } = string.Empty;

        public MembershipEditDto? MembershipForEdit { get; set; }
        public bool UpdateCalled { get; private set; }
        public Guid? LastUpdateMembershipId { get; private set; }
        public string LastUpdatePlanName { get; private set; } = string.Empty;
        public int LastUpdateVisits { get; private set; }
        public bool LastUpdateIsUnlimited { get; private set; }

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<MembershipEditDto?> GetMembershipForEditAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new InvalidOperationException("read failed");
            }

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

        public Task<IReadOnlyList<TenantMembershipView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<TenantMembershipView>>([]);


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
            CancellationToken cancellationToken,
            int? pauseDaysAllowed = null,
            int? firstVisitStartWithinDays = null, Guid? sourcePlanId = null)
        {
            LastTenantId = tenantId.Value;
            CreatedClientId = clientId;
            CreatedPlanName = planName;
            CreatedVisits = visits;
            CreatedIsUnlimited = isUnlimited;
            CreatedValidFrom = validFrom;
            CreatedValidUntil = validUntil;
            CreateCalled = true;
            CreatedMembershipId = Guid.NewGuid();
            return Task.FromResult(new MembershipDto(CreatedMembershipId.Value, clientId, planName, visits, "Active", validFrom, validUntil));
        }

        public Task<MembershipDto> ResumeMembershipAsync(TenantId tenantId, Guid membershipId, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> ExtendMembershipAsync(TenantId tenantId, Guid membershipId, DateTimeOffset newValidUntil, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MembershipDto>> GetExpiringAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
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

        public Task<IReadOnlyDictionary<Guid, int>> GetActiveCountsByPlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());

        public Task<IReadOnlyList<MembershipPlanDto>> GetPlansAsync(TenantId tenantId, bool activeOnly, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MembershipPlanDto>>([]);

        public Task<MembershipPlanDto> CreatePlanAsync(TenantId tenantId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null) =>
            Task.FromResult(new MembershipPlanDto(Guid.NewGuid(), name, visitCount, isUnlimited, validityDays, priceKopecks, IsActive: true));

        public Task<MembershipPlanDto> UpdatePlanAsync(TenantId tenantId, Guid planId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, PlanPauseAllowanceEdit? pauseAllowance = null, PlanFirstVisitStartEdit? firstVisitStart = null) =>
            Task.FromResult(new MembershipPlanDto(planId, name, visitCount, isUnlimited, validityDays, priceKopecks, IsActive: true));

        public Task<MembershipPlanDto> SetPlanActiveAsync(TenantId tenantId, Guid planId, bool isActive, CancellationToken cancellationToken) =>
            Task.FromResult(new MembershipPlanDto(planId, string.Empty, 0, false, 0, 0, isActive));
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

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Card reads are not used by this test.");

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException("Create mutation is not used by this test.");

        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException("Create mutation is not used by this test.");

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException("Update mutation is not used by this test.");

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Inactivate mutation is not used by this test.");
        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Reactivate mutation is not used by this test.");

        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException("Note mutation is not used by this test.");

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }
}
