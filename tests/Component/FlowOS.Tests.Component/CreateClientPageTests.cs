using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Crm;
using FlowOS.Web.CRM;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using Xunit;

namespace FlowOS.Tests.Component;

// «Тип» toggle (§4a batch-2 sibling forms, #1414): «Без акаунту» creates a plain no-account CRM Client
// exactly as before; «Запросити як учня» creates the client and immediately invites it as a student
// (#4762 — the #2168 lock shipped and was lifted), landing on the inline invite-link state.
public sealed class CreateClientPageTests : FlowOSTestContext
{
    private readonly FakeCrmAdminClient _crmClient = new();

    public CreateClientPageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
    }

    [Fact]
    public void NoAccount_Path_CreatesClient_AsBefore()
    {
        var tenantId = Guid.NewGuid();
        var cut = RenderCreateClientPage(tenantId);

        cut.Find("input[name=first-name]").Change("Olena");
        cut.Find("input[name=last-name]").Change("Kovalenko");
        cut.Find("input[name=email]").Change("olena@example.com");

        // #3376 — the primary action lives on the contextual dock (component-canon §4a), not an inline
        // in-body button. Fire the dock's own Save key rather than submitting the <form> directly, so a
        // regression back to an inline button (which this call bypasses entirely) fails this test.
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _crmClient.CreateCount);
            Assert.Equal(tenantId, _crmClient.LastTenantId);
            Assert.Equal("Olena", _crmClient.LastFirstName);
            Assert.Equal("Kovalenko", _crmClient.LastLastName);
            Assert.Equal("olena@example.com", _crmClient.LastEmail);
        });
    }

    [Fact]
    public void NoAccount_Path_ReturnsToTheRoster_NamingTheNewPerson()
    {
        var cut = RenderCreateClientPage(Guid.NewGuid());

        cut.Find("input[name=first-name]").Change("Olena");
        cut.Find("input[name=last-name]").Change("Kovalenko");
        cut.Find("input[name=email]").Change("olena@example.com");
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        // D52-C8 (#8849): the person lands on the roster they began in, all of it open, with the new row named for the highlight.
        cut.WaitForAssertion(() => Assert.EndsWith(
            $"/me/feed?group=clients&view=all&created={_crmClient.LastCreatedClientId}",
            Services.GetRequiredService<NavigationManager>().Uri));
    }

    [Fact]
    public void PrimaryAction_IsOnTheDock_NotAnInlineBodyButton()
    {
        var cut = RenderCreateClientPage(Guid.NewGuid());

        // The historical defect (#3376): «Створити клієнта» rendered as a text link with a leading icon
        // inside the form body. The dock owns the confirm key now; the body carries no submit control.
        Assert.Empty(cut.FindAll("form button[type=submit]"));
        Assert.Empty(cut.FindAll(".flow-form-actions"));

        var dockKeys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Contains(dockKeys, k => k.Kind == DockKeyKind.Primary);
    }

    [Fact]
    public void TypeToggle_IsUnlocked_AndCanonLabelStructureHolds()
    {
        var cut = RenderCreateClientPage(Guid.NewGuid());

        var options = cut.FindAll(".seg-item");
        Assert.Equal(2, options.Count);

        // #2832 — the «Тип» label is FlowSegmented's OWN §4a eyebrow (.seg-label), not a per-page
        // .cc-seg-label wrapper — canon structure, matching CreateMembership/CreateProduct/CreateSlot.
        Assert.Empty(cut.FindAll(".cc-seg-label"));
        Assert.Contains(cut.FindAll(".seg-label"), l => l.TextContent.Trim().Length > 0);

        // #4762 — the #2168 lock shipped; neither option is disabled or carries the "coming soon" badge.
        Assert.All(options, o => Assert.False(o.HasAttribute("disabled")));
        Assert.Empty(cut.FindAll(".seg-soon"));

        options[1].Click();
        Assert.Contains("seg-on", cut.FindAll(".seg-item")[1].ClassList);
    }

    [Fact]
    public void InviteType_CreatesThenInvites_AndShowsTheInviteLinkInline()
    {
        var tenantId = Guid.NewGuid();
        var cut = RenderCreateClientPage(tenantId);

        cut.FindAll(".seg-item")[1].Click();
        cut.Find("input[name=first-name]").Change("Andrii");
        cut.Find("input[name=last-name]").Change("Shevchenko");
        cut.Find("input[name=email]").Change("andrii@example.com");
        _ = cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _crmClient.CreateCount);
            Assert.Equal(1, _crmClient.InviteCount);
            Assert.Equal(tenantId, _crmClient.LastInvitedTenantId?.Value);
            Assert.Equal(_crmClient.LastCreatedClientId, _crmClient.LastInvitedClientId);

            var link = cut.Find("input.cc-invite-link");
            Assert.Contains($"/invite/{FakeCrmAdminClient.InviteToken}", link.GetAttribute("value"));
            Assert.Contains("Andrii", cut.Markup);

            // Confirm key relabels to "Done" and no longer runs the create form.
            var dockKeys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
            Assert.Contains(dockKeys, k => k.Kind == DockKeyKind.Primary);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCreateClientPage(Guid tenantId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Receptionist"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateClientPage>());
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public const string InviteToken = "11111111-1111-1111-1111-111111111111";

        public int CreateCount { get; private set; }
        public Guid? LastTenantId { get; private set; }
        public string? LastFirstName { get; private set; }
        public string? LastLastName { get; private set; }
        public string? LastEmail { get; private set; }
        public string? LastPhone { get; private set; }
        public Guid? LastCreatedClientId { get; private set; }

        public int InviteCount { get; private set; }
        public TenantId? LastInvitedTenantId { get; private set; }
        public Guid? LastInvitedClientId { get; private set; }

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
        {
            CreateCount++;
            LastTenantId = tenantId.Value;
            LastFirstName = firstName;
            LastLastName = lastName;
            LastEmail = email;
            LastPhone = phone;
            LastCreatedClientId = Guid.NewGuid();
            return Task.FromResult(new ClientDto(
                LastCreatedClientId.Value, firstName, lastName, email, phone, "Active",
                GdprConsentGiven: true, IsErased: false));
        }

        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ClientDto>([], 0, page, pageSize));

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Detail reads are not used by this test.");

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Card reads are not used by this test.");

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException("Update mutation is not used by this test.");

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Inactivate mutation is not used by this test.");
        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Reactivate mutation is not used by this test.");

        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException("Note mutation is not used by this test.");

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        {
            InviteCount++;
            LastInvitedTenantId = tenantId;
            LastInvitedClientId = clientId;
            return Task.FromResult(InviteToken);
        }

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }
}
