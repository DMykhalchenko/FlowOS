// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — a GDPR request arrived, and the platform administrators are told it did. Shared by the two
/// events that mean "someone is now owed something" (<c>DataExportRequested</c>,
/// <c>AccountDeletionRequested</c>); the subclasses supply only the event type and the template key.
/// </summary>
/// <remarks>
/// <para>Until this handler, the deadline was enforced by the habit of opening /platform/privacy-requests.
/// GDPR Art. 12(3) gives one month from the request, and a queue nobody is alerted to is a weaker net than
/// one that pages someone.</para>
///
/// <para>The fan-out itself — the roster, the platform tenant, the channels, and the rule that a request
/// is stamped as alerted only when somebody was really reached — lives in
/// <see cref="PrivacyRequestAdminAlerter"/>, shared with the periodic sweep that re-alerts a request
/// nobody answered (#3915). This handler's whole job is reading the event and firing once.</para>
///
/// <para>Web layer, like every outbox consumer here: Platform must not reference Notifications (#1904).</para>
/// </remarks>
public abstract class PrivacyRequestArrivedNotificationHandler : IOutboxEventHandler
{
    private readonly PrivacyRequestAdminAlerter _alerter;
    private readonly IActorAddressResolver _addresses;

    protected PrivacyRequestArrivedNotificationHandler(PrivacyRequestAdminAlerter alerter, IActorAddressResolver addresses)
    {
        _alerter = alerter;
        _addresses = addresses;
    }

    public abstract string EventType { get; }

    /// <summary>The obligation this event opened, as its own notification type.</summary>
    protected abstract string TemplateKey { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestedPayload>(message.Payload);

        // Every member, not just the null literal — `Deserialize` returns null only for a JSON `null`, so
        // a payload missing a field would pass a bare `?? throw` and die further down on a
        // NullReferenceException that names neither the field nor the event.
        if (payload?.ActorId is null || payload.RequestId is null)
            throw new InvalidOperationException("outbox.privacy_request_unreadable");

        var requestId = new PrivacyRequestId(payload.RequestId.Value);

        // #5502 — the requester's email, the same identifying attribute the operator queue already shows
        // (`PrivacyRequestQueueItem.SubjectEmail`), not a display name most actor types never have. Read
        // AS OF NOW, same as `PrivacyRequestCompletedNotificationHandler`/`PrivacyRequestRejectedNotification
        // Handler` already do for the subject's own copy — the account may be gone by the time this fires,
        // and a missing address degrades to the template's static, name-free text.
        var email = await _addresses.ResolveEmailAsync(new PlatformActorId(payload.ActorId.Value), cancellationToken)
            .ConfigureAwait(false);
        IReadOnlyDictionary<string, string>? parameters = !string.IsNullOrWhiteSpace(email)
            ? new Dictionary<string, string> { ["Name"] = email }
            : null;

        // The request id alone, deliberately: this is the ONE alert that says "this just arrived", and a
        // redelivery of it must collide with the row the first attempt wrote. The reminders carry a
        // window in their key precisely because they are not this.
        await _alerter
            .AlertAsync(requestId, TemplateKey, requestId.Value.ToString(), parameters, cancellationToken, isRequeue: message.WasRequeued)
            .ConfigureAwait(false);
    }

    // Both arrival events share this shape exactly. Value objects serialise as { "Value": "<guid>" }.
    // Nullable against the usual rule, for the reason given at the check above: an absent member has to be
    // visible here, because this is JSON off a database row rather than a value the type system vouches for.
    private sealed record PrivacyRequestedPayload(GuidValue? ActorId, GuidValue? RequestId, DateTimeOffset RequestedAtUtc);

    private sealed record GuidValue(Guid Value);
}
