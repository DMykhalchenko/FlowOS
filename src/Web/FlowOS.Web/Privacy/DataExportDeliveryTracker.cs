// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4619 — turns the Notifications module's own delivery verdict on the export-ready message into the
/// data-export package's outcome. Shared by the two verdicts; the subclasses supply the event type and
/// what to do about it.
/// </summary>
/// <remarks>
/// <para><b>This exists because "delivered" is a ruling, not a synonym for "sent".</b> The owner ruling on
/// #4539 is that delivery means the transport ACCEPTED the message — requesting a notification only
/// enqueues one, and completing the privacy request on an enqueue would discharge a GDPR obligation
/// against a message that never went out.</para>
///
/// <para><b>The email leg is the only verdict this tracker can see.</b> An in-app notification is marked
/// Sent inside <c>Create()</c> rather than through <c>MarkSent</c>, so it raises no <c>NotificationSent</c>
/// at all: its row is the accepted message, and <see cref="BeginDataExportPackageAssemblyHandler"/> records that
/// delivery itself when it writes the card (#12191). An e-mail verdict arriving after it is a no-op either way.</para>
///
/// <para>The notification is read back rather than trusted from the event, because the event carries no
/// template key: every notification in the platform raises these two, and a tracker that did not ask would
/// act on somebody's booking confirmation.</para>
///
/// <para><b>There is a third outcome neither subclass can see: no verdict at all</b> (#4668). The email
/// dispatcher returns early when no sender is configured, so on such a host neither event is ever raised
/// and the package sits in Built indefinitely — not delivered, not failed, indistinguishable from a
/// handover still in flight. That needs a periodic pass over the table rather than another subscriber
/// here, which is why it is filed rather than fixed in this file.</para>
/// </remarks>
public abstract class DataExportDeliveryTracker : IOutboxEventHandler
{
    private readonly INotificationRepository _notifications;
    private readonly ILogger _logger;

    protected DataExportDeliveryTracker(INotificationRepository notifications, ILogger logger)
    {
        _notifications = notifications;
        _logger = logger;
    }

    public abstract string EventType { get; }

    protected ILogger Logger => _logger;

    /// <summary>Whether this verdict is one to act on at all — a retryable failure is not.</summary>
    protected virtual bool IsFinal(NotificationDeliveryPayload payload) => true;

    protected abstract Task ActAsync(
        DataExportPackageId packageId, NotificationDeliveryPayload payload, CancellationToken cancellationToken);

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<NotificationDeliveryPayload>(message.Payload);

        // Every member, not just the null literal — an absent one must be visible here rather than
        // arriving as a default, which is JSON off a database row rather than a value the type system
        // vouches for.
        if (payload?.NotificationId is null)
            throw new InvalidOperationException("outbox.notification_delivery_unreadable");

        // DEC-366 — a request with no studio has no tenant, and this handler fires for EVERY notification the platform delivers. The export-ready
        // message is sent under the platform tenant (TenantId.Platform, an empty Guid — a value, never null), so a null tenant is not one of ours:
        // returning is the answer, and throwing here would make the first studio-less delivery a poison row for every subscriber of its event.
        //
        // Two things look the same from the payload alone — a request that genuinely has no studio, and a payload that LOST its tenant (written by an
        // older binary, a bad migration). The row tells them apart: asked for by (id, no tenant), it exists only if its tenant column really is NULL.
        // Found: a studio-less request, not ours, nothing to say. Not found: the payload lost a tenant the row has (or the row is gone) — worth a
        // warning, and still no throw, because a throw here is a poison row for every other subscriber of the event.
        if (payload.TenantId is null)
        {
            var studioLess = await _notifications
                .FindAsync(
                    new FlowOS.Modules.Notifications.Domain.ValueObjects.NotificationId(payload.NotificationId.Value),
                    tenantId: null,
                    cancellationToken)
                .ConfigureAwait(false);
            if (studioLess is null)
                _logger.LogWarning(
                    "A delivery verdict for notification {NotificationId} carries no tenant, and no studio-less request has that id; the payload lost its tenant or the row is gone.",
                    payload.NotificationId.Value);

            return;
        }

        if (!IsFinal(payload))
            return;

        var notification = await _notifications
            .FindAsync(
                new FlowOS.Modules.Notifications.Domain.ValueObjects.NotificationId(payload.NotificationId.Value),
                new TenantId(payload.TenantId.Value),
                cancellationToken)
            .ConfigureAwait(false);

        // Gone, or not ours. Both are ordinary: this fires for EVERY notification the platform delivers.
        if (notification is null || notification.TemplateKey != PrivacyNotificationTemplateKeys.ExportReady)
            return;

        // The correlation key is the package id the sending handler put there. A value that will not parse
        // means somebody sent this template key under a different convention, and acting on a guess would
        // touch the wrong package.
        if (!Guid.TryParse(notification.CorrelationKey, out var packageId))
        {
            _logger.LogWarning(
                "An {TemplateKey} notification carries a correlation key that is not a package id: {CorrelationKey}.",
                PrivacyNotificationTemplateKeys.ExportReady, notification.CorrelationKey);
            return;
        }

        await ActAsync(new DataExportPackageId(packageId), payload, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The fields both delivery events share, plus the failure half the retry verdict needs.
    /// </summary>
    /// <remarks>
    /// One record for two events: <c>NotificationSent</c> simply has no <c>WillRetry</c> or
    /// <c>FailureCode</c>, and System.Text.Json leaves what an event does not carry at its default —
    /// which the sent subclass never reads.
    /// </remarks>
    public sealed record NotificationDeliveryPayload(
        GuidValue? TenantId,
        GuidValue? NotificationId,
        bool WillRetry,
        string? FailureCode);

    public sealed record GuidValue(Guid Value);
}
