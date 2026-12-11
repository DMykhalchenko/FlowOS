// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

/// <summary>
/// One (studio, channel, failure code) group, currently failed, for #5988's cross-tenant operability view.
/// Carries no recipient and no template — a queue-list count, never a subject (ADR-0022 §2: "not audited:
/// queue lists that carry no personal data").
/// </summary>
public sealed record NotificationFailureGroup(
    Guid TenantId, NotificationChannel Channel, string FailureCode, int Count, DateTimeOffset LastFailedAtUtc);

/// <summary>
/// The cross-tenant read behind <c>/platform/notifications</c>'s failure section.
/// <see cref="CrossTenantReadAttribute"/> keeps it reachable only from an <c>Application.PlatformAdmin</c>
/// namespace (ADR-0022 §3) — even though this one method needs no operator context, the read itself spans
/// every tenant's <see cref="Domain.Entities.NotificationRequest"/> rows with no <c>TenantId</c> predicate.
/// </summary>
/// <summary>Final outcomes of the window: requests delivered, and requests that failed with no further attempt coming.</summary>
public sealed record NotificationDeliveryOutcomes(int Delivered, int FailedFinally)
{
    /// <summary>Null when nothing was delivered or failed: no traffic is not a 100 % share, it is no figure (unknown is not zero).</summary>
    public decimal? DeliveredShare => Delivered + FailedFinally is var all and > 0 ? (decimal)Delivered / all : null;
}

/// <summary>
/// One failed delivery of the last day for «Не доставлено · 24 год» (DEC-305, #7559). The recipient is the opaque
/// <c>actor:</c> / <c>client:</c> reference, never an address; the page shows it masked. No template parameters, no body.
/// </summary>
public sealed record UndeliveredNotification(
    Guid Id, Guid? TenantId, NotificationChannel Channel, string TemplateKey, string RecipientRef,
    string FailureCode, DateTimeOffset FailedAtUtc, int Attempts, bool WillRetry);

/// <summary>
/// One channel's week for the cards of the board <c>PlatformDelivery</c> (DEC-305 D34-D1, #7559): how many deliveries were requested, how
/// many reached their recipient, how many failed with no attempt coming, and the most frequent failure code among those. Counts only.
/// </summary>
public sealed record ChannelWeek(NotificationChannel Channel, int Requested, int Delivered, int FailedFinally, string? MainFailureCode)
{
    /// <summary>Null when nothing reached an outcome: no traffic is no figure, not 100 % (unknown is not zero).</summary>
    public decimal? DeliveredShare => Delivered + FailedFinally is var all and > 0 ? (decimal)Delivered / all : null;
}

[CrossTenantRead]
public interface IPlatformAdminNotificationRepository
{
    /// <summary>
    /// Rows currently <c>Failed</c> (a later successful retry moves a row to <c>Sent</c> and drops it here —
    /// see <see cref="Domain.Entities.NotificationRequest.MarkSent"/>), grouped by studio, channel and
    /// failure code, within the window. No cap: the operator page bounds itself by window, not by row count,
    /// the same choice the metrics page's current-state counts make.
    /// </summary>
    Task<IReadOnlyList<NotificationFailureGroup>> ListFailureGroupsAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Counts only, studio-less requests included (DEC-366) — the share is about the platform's delivery, not a studio's board.</summary>
    Task<NotificationDeliveryOutcomes> CountDeliveryOutcomesAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Deliveries currently <c>Failed</c> that failed inside the window and that no operator discarded, newest first, at most
    /// <paramref name="limit"/>. Studio-less requests included: here the row is about a person's delivery, not a studio's board.
    /// </summary>
    Task<IReadOnlyList<UndeliveredNotification>> ListUndeliveredAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, int limit, CancellationToken cancellationToken);

    /// <summary>The request an operator acts on, from any studio or none (DEC-305).</summary>
    Task<NotificationRequest?> FindForOperatorAsync(NotificationId id, CancellationToken cancellationToken);

    /// <summary>Commits an operator action; a retry that collides with a newer pending request for the same key is refused as <c>notification.duplicate_request</c>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Per channel of <paramref name="channels"/>, requests made inside the window and their outcomes so far; every channel asked for is
    /// answered, a quiet one with zeros. Studio-less requests included.
    /// </summary>
    /// <summary>
    /// One channel's row of the operator's table of providers (DEC-321, #7585): the newest delivery or final failure of the channel, and its final
    /// failures since <paramref name="failuresSinceUtc"/>. Studio-less requests included. A channel served by more than one bot (the platform's
    /// and a studio's own Telegram bot) is counted whole: the request does not record which bot sent it.
    /// </summary>
    Task<ProviderActivity> GetChannelActivityAsync(
        NotificationChannel channel, DateTimeOffset failuresSinceUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChannelWeek>> CountChannelWeekAsync(
        IReadOnlyCollection<NotificationChannel> channels, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
}
