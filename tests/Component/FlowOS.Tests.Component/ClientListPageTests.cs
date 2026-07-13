using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.Crm;
using FlowOS.Web.CRM;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class ClientListPageTests : FlowOSTestContext
{
    private readonly FakeCrmAdminClient _crmClient = new();

    public ClientListPageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
    }

    [Fact]
    public void Should_Render_Tenant_Scoped_Clients_For_Current_Studio()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        _crmClient.ClientsByTenant[tenantId] =
        [
            new ClientDto(
                Guid.NewGuid(),
                "Olena",
                "Kovalenko",
                "olena@example.com",
                "+380501112233",
                "Active",
                GdprConsentGiven: true,
                IsErased: false)
        ];
        _crmClient.ClientsByTenant[otherTenantId] =
        [
            new ClientDto(
                Guid.NewGuid(),
                "Andrii",
                "Shevchenko",
                "andrii@example.com",
                null,
                "Active",
                GdprConsentGiven: true,
                IsErased: false)
        ];

        var cut = RenderClientListPage(tenantId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Olena Kovalenko", cut.Markup);
            Assert.Contains("olena@example.com", cut.Markup);
            Assert.DoesNotContain("Andrii Shevchenko", cut.Markup);
            Assert.DoesNotContain("andrii@example.com", cut.Markup);
            Assert.Equal(tenantId, _crmClient.LastTenantId);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderClientListPage(Guid tenantId)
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
            .AddChildContent<ClientListPage>());
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public Dictionary<Guid, IReadOnlyList<ClientDto>> ClientsByTenant { get; } = [];

        public Guid? LastTenantId { get; private set; }

        public Task<PagedResult<ClientDto>> SearchClientsAsync(
            TenantId tenantId,
            string? searchTerm,
            int page,
            int pageSize,
            CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            ClientsByTenant.TryGetValue(tenantId.Value, out var clients);

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                clients = (clients ?? [])
                    .Where(c => c.FirstName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)
                        || c.LastName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)
                        || c.Email.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            clients ??= [];
            return Task.FromResult(new PagedResult<ClientDto>(clients, clients.Count, page, pageSize));
        }

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException("Detail reads are not used by this test.");

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);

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
