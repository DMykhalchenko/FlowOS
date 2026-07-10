using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

public abstract class FlowOSTestContext : BunitContext
{
    protected FlowOSTestContext()
    {
        Services.AddAuthorization(options =>
            options.AddPolicy(AuthorizationPolicies.StudioStaff, p => p.RequireAuthenticatedUser()));
        Services.RemoveAll<IAuthorizationService>();
        Services.AddSingleton<IAuthorizationService, AllowAuthorizationService>();

        // Mirror the app's cross-cutting localization DI so any component/layout that embeds a
        // localized control (e.g. FlowLanguageSwitcher in the header) renders under bUnit.
        Services.AddLogging();
        Services.AddLocalization(options => options.ResourcesPath = "Resources");

        // FlowIcon injects IIconRegistry; register the real singleton so any component that
        // uses FlowIcon (directly or transitively) can render without injection errors.
        Services.AddSingleton<IIconRegistry, IconRegistry>();

        // DiscoverPage and FlowFeed inject IActiveFeedStore; register a no-op stub so
        // components render without requiring the real StudentFeedSource → IStudentClient chain.
        Services.AddScoped<IActiveFeedStore, NullActiveFeedStore>();

        // FeedPage injects IPractitionerScheduleClient for the «Простори» claim action (#2322); register
        // a no-op stub so any test rendering FeedPage doesn't need the full Scheduling client chain.
        Services.AddScoped<IPractitionerScheduleClient, NullPractitionerScheduleClient>();

        // FeedPage injects IHostPaymentClient for the «Оплати» Accept/Record sheets (#2326); register
        // a no-op stub so any test rendering FeedPage doesn't need the full Payments client chain.
        Services.AddScoped<IHostPaymentClient, NullHostPaymentClient>();

        // MainLayout injects INotificationsAdminClient for the unread badge; register a no-op
        // stub so any test that renders MainLayout doesn't require the full notifications stack.
        Services.AddScoped<INotificationsAdminClient, NullNotificationsAdminClient>();

        // MainLayout injects ShellGateState (drives the dock hard-gate lock). Concrete, no deps.
        Services.AddScoped<FlowOS.Web.Components.ShellGateState>();
        // FlowDock injects ShellDockState (drives the contextual dock). Concrete, no deps.
        Services.AddScoped<FlowOS.Web.Components.ShellDockState>();

        // MainLayout injects ActiveFacetState (top-bar role switcher). Concrete, no deps.
        Services.AddScoped<FlowOS.Web.Components.ActiveFacetState>();

        // FlowEntityPicker (client/slot/product pickers) injects EntityPickerLoadGate (#2015).
        Services.AddScoped<FlowOS.Web.Components.Shared.EntityPickerLoadGate>();
    }

    private sealed class NullNotificationsAdminClient : INotificationsAdminClient
    {
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success([]));
        public Task<NotificationsAdminResult<NotificationDto>> RequestAsync(Guid tenantId, NotificationRequestInput input, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(Guid tenantId, string recipientId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success([]));
        public Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(Guid tenantId, string recipientId, string notificationType, NotificationChannel channel, bool isEnabled, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<NotificationsAdminResult<int>> GetUnreadCountAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<int>.Success(0));
        public Task<NotificationsAdminResult<bool>> MarkAllReadAsync(Guid tenantId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<bool>.Success(true));
    }

    private sealed class NullActiveFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public IReadOnlyList<FlowOS.Web.Feed.FeedGroup> GetGroups(
            PlatformActorId actorId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, IReadOnlyCollection<string> roles)
            => [];
    }

    private sealed class NullPractitionerScheduleClient : IPractitionerScheduleClient
    {
        public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
            IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PractitionerCalendarDayDto>>([]);

        public Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([]);

        public Task<ScheduleSlotDto> ClaimSlotAsync(
            TenantId tenantId, Guid slotId, PlatformActorId practitionerActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class NullHostPaymentClient : IHostPaymentClient
    {
        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<HostPaymentView?>(null);

        public Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RefundAsync(Guid tenantId, Guid paymentId, string reason, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    internal sealed class AllowAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(AuthorizationResult.Success());

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            string policyName)
            => Task.FromResult(AuthorizationResult.Success());
    }
}
