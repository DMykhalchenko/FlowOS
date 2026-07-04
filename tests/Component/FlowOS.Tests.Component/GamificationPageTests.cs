using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.Gamification;
using FlowOS.Web.CRM;
using FlowOS.Web.Gamification;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class GamificationPageTests : FlowOSTestContext
{
    private readonly FakeGamificationAdminClient _gamificationClient = new();
    private readonly FakeCrmAdminClient _crmClient = new();

    public GamificationPageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<IGamificationAdminClient>(_gamificationClient);
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
    }

    [Fact]
    public void ZeroAchievements_RendersFilledAssistEmptyState_NotTheBareGridEmptyText()
    {
        // #2024 — this used to fall through to FlowDataGrid's own bare Radzen EmptyText row
        // instead of the canon flow-state-panel (title + body) treatment.
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];
        _gamificationClient.AchievementsByTenantAndClient[(tenantId, clientId)] = [];

        var cut = RenderPage(tenantId);
        SelectClientViaPicker(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-state-panel")));
        Assert.Empty(cut.FindAll(".rz-data-grid"));
    }

    [Fact]
    public void NonZeroAchievements_RendersTheGrid_NotTheEmptyState()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] = [SeedClient(clientId)];
        _gamificationClient.AchievementsByTenantAndClient[(tenantId, clientId)] =
        [
            new AchievementDto(Guid.NewGuid(), clientId, "FirstClass", true, DateTimeOffset.Parse("2026-06-06T09:00:00Z"))
        ];

        var cut = RenderPage(tenantId);
        SelectClientViaPicker(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".rz-data-grid")));
        Assert.Empty(cut.FindAll(".flow-state-panel"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<GamificationPage>());
    }

    private static void SelectClientViaPicker(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains("Marta Doroshenko", cut.Markup));
        cut.FindAll("button").First(b => b.TextContent.Contains("Select", StringComparison.OrdinalIgnoreCase)).Click();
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

    private sealed class FakeGamificationAdminClient : IGamificationAdminClient
    {
        public Dictionary<(Guid TenantId, Guid ClientId), IReadOnlyList<AchievementDto>> AchievementsByTenantAndClient { get; } = [];

        public Task<PagedResult<AchievementDto>> GetClientAchievementsAsync(
            TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
        {
            AchievementsByTenantAndClient.TryGetValue((tenantId.Value, clientId), out var achievements);
            achievements ??= [];
            return Task.FromResult(new PagedResult<AchievementDto>(achievements, achievements.Count, page, pageSize));
        }
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public Dictionary<Guid, IReadOnlyList<ClientDto>> ClientsByTenant { get; } = [];

        public Task<PagedResult<ClientDto>> SearchClientsAsync(
            TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
        {
            ClientsByTenant.TryGetValue(tenantId.Value, out var clients);
            clients ??= [];
            return Task.FromResult(new PagedResult<ClientDto>(clients, clients.Count, page, pageSize));
        }

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
