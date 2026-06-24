using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.Notifications;
using FlowOS.Web.CRM;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class NotificationsPageTests : FlowOSTestContext
{
    private readonly FakeNotificationsAdminClient _notificationsClient = new();

    public NotificationsPageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<INotificationsAdminClient>(_notificationsClient);
        // The admin notification form embeds a FlowClientPicker (recipient selector, #946/#992),
        // which @injects ICrmAdminClient — register a stub so the page renders.
        Services.AddSingleton<ICrmAdminClient>(new StubCrmAdminClient());
    }

    [Fact]
    public void Should_Render_Empty_State_When_No_Pending_Notifications()
    {
        var tenantId = Guid.NewGuid();

        var cut = RenderNotificationsPage(tenantId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("No pending notifications", cut.Markup);
            Assert.Equal(tenantId, _notificationsClient.LastTenantId);
        });
    }

    [Fact]
    public void Should_Render_Only_Pending_Notifications_For_Current_Tenant()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        _notificationsClient.PendingByTenant[tenantId] =
        [
            new NotificationDto(
                Guid.NewGuid(),
                NotificationChannel.Email.ToString(),
                "attendance.present",
                "client:1",
                "booking:1",
                "Requested",
                DateTimeOffset.UtcNow)
        ];
        _notificationsClient.PendingByTenant[otherTenantId] =
        [
            new NotificationDto(
                Guid.NewGuid(),
                NotificationChannel.Telegram.ToString(),
                "payment.failed",
                "client:2",
                "payment:2",
                "Requested",
                DateTimeOffset.UtcNow)
        ];

        var cut = RenderNotificationsPage(tenantId);

        cut.WaitForAssertion(() =>
        {
            // The pending-notifications grid shows the internal template key "attendance.present" as a
            // readable label (#939) and the typed recipient ref "client:1" as "Client · 1" (#992).
            Assert.Contains("Attendance · Present", cut.Markup);
            Assert.Contains("Client · 1", cut.Markup);
            Assert.DoesNotContain("payment.failed", cut.Markup);
            Assert.DoesNotContain("client:2", cut.Markup);
            Assert.Equal(tenantId, _notificationsClient.LastTenantId);
        });
    }

    [Fact]
    public void Should_Render_State_Panel_When_Access_Forbidden()
    {
        // A user with a valid role but no tenant_id claim triggers the Forbidden state,
        // which renders the flow-state-panel with heading + body copy.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host)
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<NotificationsPage>());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-state-panel", cut.Markup);
            Assert.Contains("Access unavailable", cut.Markup);
            Assert.Contains("studio", cut.Markup);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderNotificationsPage(Guid tenantId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<NotificationsPage>());
    }

    private sealed class FakeNotificationsAdminClient : INotificationsAdminClient
    {
        public Dictionary<Guid, IReadOnlyList<NotificationDto>> PendingByTenant { get; } = [];

        public Guid? LastTenantId { get; private set; }

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(
            Guid tenantId,
            CancellationToken cancellationToken)
        {
            LastTenantId = tenantId;
            PendingByTenant.TryGetValue(tenantId, out var pending);

            return Task.FromResult(
                NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(pending ?? []));
        }

        public Task<NotificationsAdminResult<NotificationDto>> RequestAsync(
            Guid tenantId,
            NotificationRequestInput input,
            CancellationToken cancellationToken)
            => throw new NotSupportedException("Request mutation is not used by these tests.");

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(
            Guid tenantId,
            string recipientId,
            CancellationToken cancellationToken)
            => Task.FromResult(
                NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success(
                    (IReadOnlyList<NotificationPreferenceDto>)[]));

        public Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(
            Guid tenantId,
            string recipientId,
            string notificationType,
            NotificationChannel channel,
            bool isEnabled,
            CancellationToken cancellationToken)
            => throw new NotSupportedException("SetPreference is not used by these tests.");

        public Task<NotificationsAdminResult<int>> GetUnreadCountAsync(
            Guid tenantId,
            CancellationToken cancellationToken)
            => Task.FromResult(NotificationsAdminResult<int>.Success(0));

        public Task<NotificationsAdminResult<bool>> MarkAllReadAsync(
            Guid tenantId,
            CancellationToken cancellationToken)
            => Task.FromResult(NotificationsAdminResult<bool>.Success(true));
    }

    private sealed class StubCrmAdminClient : ICrmAdminClient
    {
        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ClientDto>([], 0, page, pageSize));

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);

        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult<ClientCardModel?>(null);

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
