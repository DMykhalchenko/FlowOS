// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Web.Security;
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
/// DEC-305 (D34-D2, #7559) — the data door of «Не доставлено · 24 год» on the board <c>PlatformDelivery</c>: the failed
/// deliveries of the last day and the operator's «Повторити зараз» / «Відкинути». Reads at Support level, actions at Admin
/// (DEC-138), both checked here before a handler is resolved. Never a message body: the rows carry none.
/// </summary>
public interface IPlatformNotificationDeliveryClient
{
    Task<OperabilitySection<IReadOnlyList<UndeliveredNotification>>> ListUndeliveredAsync(
        ClaimsPrincipal caller, CancellationToken cancellationToken);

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

    public async Task<OperabilitySection<IReadOnlyList<UndeliveredNotification>>> ListUndeliveredAsync(
        ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await _roles.IsAtLeastSupportAsync(caller).ConfigureAwait(false))
            return new OperabilitySection<IReadOnlyList<UndeliveredNotification>>(false, null);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<ListUndeliveredNotificationsForOperatorHandler>();
            var now = _clock.GetUtcNow();
            var rows = await handler
                .HandleAsync(new ListUndeliveredNotificationsForOperatorQuery(now - Window, now), cancellationToken)
                .ConfigureAwait(false);
            return new OperabilitySection<IReadOnlyList<UndeliveredNotification>>(true, rows);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Listing undelivered notifications for the platform delivery page failed");
            return new OperabilitySection<IReadOnlyList<UndeliveredNotification>>(false, null);
        }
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
