// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>Either the operator action landed, or the dot-namespaced key the page localizes — including
/// <see cref="PlatformNotificationDeliveryClient.ErrorForbidden"/>, set by this client before any handler is called.</summary>
public sealed record NotificationActionResult(bool Success, string? ErrorCode)
{
    public static NotificationActionResult Ok() => new(true, null);

    public static NotificationActionResult Fail(string errorCode) => new(false, errorCode);
}

/// <summary>
/// One row of «Не доставлено · 24 год» as the page draws it: the delivery, the recipient masked (<see cref="RecipientMask"/>), whether
/// they are a space's student (a <c>client:</c> recipient), and the space's name when there is one. The opaque reference stays here.
/// </summary>
public sealed record UndeliveredRowView(
    Guid Id, NotificationChannel Channel, string TemplateKey, DateTimeOffset FailedAtUtc, string FailureCode, int Attempts, bool WillRetry,
    string RecipientMasked, bool IsSpaceStudent, string? StudioName);

/// <summary>
/// DEC-305 (D34-D2, #7559) — the data door of «Не доставлено · 24 год» on the board <c>PlatformDelivery</c>: the failed
/// deliveries of the last day and the operator's «Повторити зараз» / «Відкинути». Reads at Support level, actions at Admin
/// (DEC-138), both checked here before a handler is resolved. Never a message body: the rows carry none.
/// </summary>
public interface IPlatformNotificationDeliveryClient
{
    Task<OperabilitySection<IReadOnlyList<UndeliveredRowView>>> ListUndeliveredAsync(
        ClaimsPrincipal caller, CancellationToken cancellationToken);

    /// <summary>D34-D1 — the cards of Telegram, Push and E-mail for the last seven days, in that order. Counts only.</summary>
    Task<OperabilitySection<IReadOnlyList<ChannelWeek>>> GetChannelWeekAsync(ClaimsPrincipal caller, CancellationToken cancellationToken);

    Task<NotificationActionResult> RetryAsync(
        Guid notificationId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken);

    Task<NotificationActionResult> DiscardAsync(
        Guid notificationId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken);
}

// ADR-0014: every operation resolves what it needs from a FRESH IServiceScopeFactory child scope.
public sealed class PlatformNotificationDeliveryClient : IPlatformNotificationDeliveryClient
{
    public const string ErrorForbidden = "platform.notifications.forbidden";

    // «Не доставлено · 24 год» (D34-D2).
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    // The channel cards (D34-D1): the last seven days, no picker — the same window as the platform home's «Тиждень у числах».
    public static readonly TimeSpan WeekWindow = TimeSpan.FromDays(7);

    // The board's cards after SMS, which the page reads from IPlatformWeekClient (codes issued, not notifications).
    public static readonly IReadOnlyList<NotificationChannel> CardChannels =
        [NotificationChannel.Telegram, NotificationChannel.WebPush, NotificationChannel.Email];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IPlatformRoleGate _roles;
    private readonly TimeProvider _clock;
    private readonly ILogger<PlatformNotificationDeliveryClient> _logger;

    public PlatformNotificationDeliveryClient(
        IServiceScopeFactory scopeFactory, IPlatformRoleGate roles, TimeProvider clock, ILogger<PlatformNotificationDeliveryClient> logger)
    {
        _scopeFactory = scopeFactory;
        _roles = roles;
        _clock = clock;
        _logger = logger;
    }

    public async Task<OperabilitySection<IReadOnlyList<UndeliveredRowView>>> ListUndeliveredAsync(
        ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await _roles.IsAtLeastSupportAsync(caller).ConfigureAwait(false))
            return new OperabilitySection<IReadOnlyList<UndeliveredRowView>>(false, null);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<ListUndeliveredNotificationsForOperatorHandler>();
            var now = _clock.GetUtcNow();
            var rows = await handler
                .HandleAsync(new ListUndeliveredNotificationsForOperatorQuery(now - Window, now), cancellationToken)
                .ConfigureAwait(false);

            var views = new List<UndeliveredRowView>(rows.Count);
            var studios = new Dictionary<Guid, string?>();
            foreach (var row in rows)
            {
                var studioName = row.TenantId is { } t ? await StudioNameAsync(scope.ServiceProvider, t, studios, cancellationToken).ConfigureAwait(false) : null;
                var (masked, isStudent) = await RecipientAsync(scope.ServiceProvider, row, cancellationToken).ConfigureAwait(false);
                views.Add(new UndeliveredRowView(
                    row.Id, row.Channel, row.TemplateKey, row.FailedAtUtc, row.FailureCode, row.Attempts, row.WillRetry, masked, isStudent, studioName));
            }

            return new OperabilitySection<IReadOnlyList<UndeliveredRowView>>(true, views);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Listing undelivered notifications for the platform delivery page failed");
            return new OperabilitySection<IReadOnlyList<UndeliveredRowView>>(false, null);
        }
    }

    public async Task<OperabilitySection<IReadOnlyList<ChannelWeek>>> GetChannelWeekAsync(ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await _roles.IsAtLeastSupportAsync(caller).ConfigureAwait(false))
            return new OperabilitySection<IReadOnlyList<ChannelWeek>>(false, null);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var now = _clock.GetUtcNow();
            var weeks = await scope.ServiceProvider.GetRequiredService<GetChannelWeekForOperatorHandler>()
                .HandleAsync(new GetChannelWeekForOperatorQuery(CardChannels.ToList(), now - WeekWindow, now), cancellationToken)
                .ConfigureAwait(false);
            return new OperabilitySection<IReadOnlyList<ChannelWeek>>(true, weeks);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting the week per channel for the platform delivery page failed");
            return new OperabilitySection<IReadOnlyList<ChannelWeek>>(false, null);
        }
    }

    // Decoration, never a dependency (the discipline of NotificationsOperabilityAdminClient's studio names): a failed lookup shows «•••»
    // or no space rather than failing a list whose evidence is already in hand.
    private async Task<(string Masked, bool IsSpaceStudent)> RecipientAsync(IServiceProvider sp, UndeliveredNotification row, CancellationToken cancellationToken)
    {
        if (!RecipientRef.TryParse(row.RecipientRef, out var recipient))
            return (RecipientMask.Hidden, false);

        try
        {
            if (recipient.IsActor)
            {
                var user = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(recipient.Id.ToString()).ConfigureAwait(false);
                return (RecipientMask.Of(user?.PhoneNumber, user?.Email), false);
            }

            if (row.TenantId is not { } tenant)
                return (RecipientMask.Hidden, true);

            var client = await sp.GetRequiredService<IClientRepository>()
                .FindAsync(new ClientId(recipient.Id), new TenantId(tenant), cancellationToken)
                .ConfigureAwait(false);
            return client is null || client.IsErased ? (RecipientMask.Hidden, true) : (RecipientMask.Of(client.Phone, client.Email), true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Masking the recipient of notification {NotificationId} failed", row.Id);
            return (RecipientMask.Hidden, recipient.IsClient);
        }
    }

    private async Task<string?> StudioNameAsync(IServiceProvider sp, Guid tenant, Dictionary<Guid, string?> cache, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(tenant, out var known))
            return known;

        string? name;
        try
        {
            name = (await sp.GetRequiredService<ITenantRepository>().FindAsync(new TenantId(tenant), cancellationToken).ConfigureAwait(false))?.Name;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Resolving the space name {TenantId} for the platform delivery page failed", tenant);
            name = null;
        }

        cache[tenant] = name;
        return name;
    }

    public Task<NotificationActionResult> RetryAsync(
        Guid notificationId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => ActAsync(notificationId, OperatorNotificationAction.RetryNow, reason, @operator, caller, cancellationToken);

    public Task<NotificationActionResult> DiscardAsync(
        Guid notificationId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken)
        => ActAsync(notificationId, OperatorNotificationAction.Discard, reason, @operator, caller, cancellationToken);

    private async Task<NotificationActionResult> ActAsync(
        Guid notificationId, OperatorNotificationAction action, string reason, OperatorContext @operator, ClaimsPrincipal caller,
        CancellationToken cancellationToken)
    {
        // Checked BEFORE the handler is resolved: a Support or Operator caller never touches a delivery.
        if (!await _roles.IsAtLeastAdminAsync(caller).ConfigureAwait(false))
            return NotificationActionResult.Fail(ErrorForbidden);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<OperatorNotificationActionHandler>();
        try
        {
            await handler
                .HandleAsync(new OperatorNotificationActionCommand(notificationId, action, @operator.Actor, reason), cancellationToken)
                .ConfigureAwait(false);
            return NotificationActionResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // notification.{not_found,not_failed,operator_reason_required,retry_content_gone,duplicate_request} reach the page as codes.
            return NotificationActionResult.Fail(ex.Message);
        }
    }
}
