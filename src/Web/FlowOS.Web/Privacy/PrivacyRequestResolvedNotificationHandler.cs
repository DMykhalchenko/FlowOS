// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — a GDPR request was resolved, and the person it concerns is told. Shared by the two terminal
/// events (<c>PrivacyRequestCompleted</c>, <c>PrivacyRequestRejected</c>); the subclasses supply only the
/// event type and the template key per obligation.
/// </summary>
/// <remarks>
/// <para>Both surfaces #3860 shipped say a human will be in touch, and until this handler that was made
/// true by someone remembering to be.</para>
///
/// <para><b>The subject is addressed as an ACTOR, not as a client.</b> A privacy request is made by a
/// person about themselves and spans every studio they have ever dealt with; a client ref is one studio's
/// row for them and would reach the wrong scope, or nothing at all for a person no studio holds. The
/// tenant is <see cref="TenantId.Platform"/> for the same reason it is on the arrival half — see
/// <see cref="PrivacyRequestArrivedNotificationHandler"/> for why that is the existing answer rather than
/// an invented one.</para>
///
/// <para><b>The resolution note never reaches the person, and the payload is why.</b>
/// <c>PrivacyRequestRejected.Reason</c> is the operator's audit record, written as working shorthand
/// (#3860 kept it off both subject-facing surfaces deliberately). This handler's payload record does not
/// DECLARE that field — System.Text.Json drops what the target does not declare — so the omission is
/// structural rather than a discipline someone must remember while editing a template. The grounds for a
/// refusal still reach the person: as prose written for them, by the human the message says will be in
/// touch.</para>
/// </remarks>
public abstract class PrivacyRequestResolvedNotificationHandler : IOutboxEventHandler
{
    // Email because the news must reach someone who is not looking at FlowOS — and, for a resolved
    // deletion, may have no reason to open it again. In-app because that is where they asked.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private readonly RequestNotificationHandler _requestNotification;
    private readonly IActorAddressResolver _addresses;
    private readonly ILogger _logger;

    protected PrivacyRequestResolvedNotificationHandler(
        RequestNotificationHandler requestNotification,
        IActorAddressResolver addresses,
        ILogger logger)
    {
        _requestNotification = requestNotification;
        _addresses = addresses;
        _logger = logger;
    }

    public abstract string EventType { get; }

    /// <summary>
    /// Whether the subject's address must be captured NOW rather than resolved when the email is sent.
    /// </summary>
    /// <remarks>
    /// False by default, and the default is the one to keep: an address read at send time is an address
    /// that is current, and a copy of it on a notification row is personal data in a second place. Only
    /// override where the account the address would be read from may not survive until then — see
    /// <see cref="PrivacyRequestCompletedNotificationHandler"/>, the one case.
    /// </remarks>
    protected virtual bool CapturesSubjectAddress(PrivacyRequestType requestType) => false;

    /// <summary>
    /// The notification type for this outcome and this obligation, or null for a request type — or a
    /// resolver — this handler has no message for.
    /// </summary>
    /// <param name="resolvedBy">
    /// Who discharged the obligation: an operator's name, or one of the <c>system:</c> resolvers. It is
    /// a ROUTING input and never message content — see the payload record below for why this one field
    /// is declared while the rejection reason still is not.
    /// </param>
    protected abstract string? TemplateKeyFor(PrivacyRequestType requestType, string? resolvedBy);

    // #12191 — the in-app card opens «Приватність», where an export is taken in the app; it carries nothing else. Not after a
    // completed deletion: the account it would open is gone. On the in-app row only, so no privacy letter gains a button.
    internal static IReadOnlyDictionary<string, string> InAppParameters(string templateKey) =>
        templateKey == FlowOS.Modules.Notifications.Domain.Taxonomy.PrivacyNotificationTemplateKeys.DeletionCompleted
            ? ImmutableDictionary<string, string>.Empty
            : ImmutableDictionary<string, string>.Empty.Add(NotificationParameterKeys.TargetRoute, PrivacyPage);

    /// <summary>«Приватність» in the settings, where the person sees their requests and takes their export (#12191).</summary>
    internal const string PrivacyPage = "/settings?active=privacy";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestResolvedPayload>(message.Payload);

        // Every member is checked, not just the null literal. `Deserialize` returns null only for a JSON
        // `null`, so a payload MISSING a field — an older row, a field renamed on the event — would sail
        // past a bare `?? throw` and die later on a NullReferenceException that names nothing.
        //
        // RequestType is the member that makes this more than tidiness. It is a non-nullable enum in the
        // event, so an absent value deserializes to ordinal 0 — `DataExport` — and the switch below cannot
        // tell that apart from a real export. The subject of an ACCOUNT DELETION would be told their data
        // export is done. Declaring it nullable here is what turns a silent wrong message into a refusal.
        if (payload?.ActorId is null || payload.RequestId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_resolved_unreadable");

        var templateKey = TemplateKeyFor(payload.RequestType.Value, payload.ResolvedBy);
        if (templateKey is null)
        {
            // Either a request type added to the enum without a message for it, or a resolution whose
            // own path already told the person (#4619). Logged rather than thrown either way: an outbox
            // row that throws is redelivered forever, and no retry will write a missing template.
            _logger.LogInformation(
                "Privacy request {RequestId} resolved as {RequestType} by {ResolvedBy}, which {EventType} has no notification for.",
                payload.RequestId.Value, payload.RequestType, payload.ResolvedBy, EventType);
            return;
        }

        var recipient = RecipientRef.ForActor(payload.ActorId.Value).ToString();
        var correlationKey = payload.RequestId.Value.ToString();
        var parameters = await CaptureAddressAsync(payload, cancellationToken).ConfigureAwait(false);

        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        TenantId.Platform, channel, templateKey, recipient, correlationKey,
                        // #3915 — the captured address goes on the EMAIL row only. It is read by the
                        // email dispatcher and by nothing else, and an in-app row is marked Sent inside
                        // Create() rather than through MarkSent, so the scrub that bounds this copy to
                        // the delivery window never runs there: the address would sit on that row for
                        // as long as the row exists. Narrower is also simply correct — an in-app
                        // notification has no address to deliver to.
                        channel == NotificationChannel.Email ? parameters : InAppParameters(templateKey),
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // The replay case. The request id is the correlation key and a request resolves once, so a
                // redelivery collides with the row the first attempt wrote.
                //
                // ABSOLUTE on in-app, where the unique index ignores status: that row IS the notification,
                // so it can never be shown twice. On EMAIL the guard covers only a row still Requested —
                // deliberately, so a later, intended resend under the same key is not blocked forever — so
                // a redelivery arriving AFTER the mail was sent would send a second one. That window is
                // real but small (the drain retries in seconds; the email worker ticks in tens of them),
                // and the failure it trades against is worse: a permanent block would mean a person whose
                // first email bounced could never be told at all.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notification on channel {Channel} for outbox message {OutboxId}: {Code}. "
                    + "Not retried — a rejection does not become acceptance.",
                    templateKey, channel, message.Id, ex.Message);
            }
        }
    }

    // #3915 — THE ADDRESS, READ AT HANDLING TIME INSTEAD OF SEND TIME. Read what this does NOT cover
    // before relying on it.
    //
    // Erasure is carried out by a human, out of band (#3878), and the email worker resolves a recipient's
    // address at SEND time from the Identity account. So a completed deletion could be requested, queued,
    // and then find no address at all — recorded as `recipient_has_no_email` with no retry, leaving the
    // person who asked to be forgotten never told that they were.
    //
    // Reading the address here closes ONE of the two orders. If the operator marks the request Completed
    // and deletes the account afterwards, the address is captured while the account is certainly present,
    // and the window that used to be the width of an email-worker tick is gone entirely.
    //
    // IT DOES NOT CLOSE THE OTHER ORDER, and no comment should imply otherwise: this runs when the
    // Completed event is DRAINED, which is strictly after the operator resolved the request. An operator
    // who deletes the account FIRST and marks the request Completed second reaches this code with the
    // account already gone, ResolveEmailAsync returns null, and the outcome is exactly what it was
    // before. Making the mechanism order-independent means capturing the address where the subject is
    // certainly present — on the PrivacyRequest when it is MADE — which puts an address on an open
    // request for its whole life and is a data-handling decision of its own. See
    // docs/architecture/data-retention.md for the ruling and what it deliberately leaves open.
    //
    // The copy is as narrow as it can be: only where CapturesSubjectAddress says the account may not
    // survive (today: a completed deletion, and nothing else), only the address, only on the email leg,
    // and the row drops it the moment delivery ends (NotificationRequest.ForgetRecipientAddress).
    //
    // A null address here changes nothing: the send-time lookup still runs and still fails the same way.
    // There is nothing to capture for someone who had no address to begin with.
    private async Task<IReadOnlyDictionary<string, string>> CaptureAddressAsync(
        PrivacyRequestResolvedPayload payload, CancellationToken cancellationToken)
    {
        if (!CapturesSubjectAddress(payload.RequestType!.Value))
            return ImmutableDictionary<string, string>.Empty;

        var address = await _addresses
            .ResolveEmailAsync(new PlatformActorId(payload.ActorId!.Value), cancellationToken)
            .ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(address))
        {
            _logger.LogWarning(
                "Privacy request {RequestId} resolved as {RequestType}, and its subject's account holds no email address "
                + "— the confirmation has nowhere to go.",
                payload.RequestId!.Value, payload.RequestType);
            return ImmutableDictionary<string, string>.Empty;
        }

        return new Dictionary<string, string> { [NotificationParameterKeys.RecipientAddress] = address };
    }

    // Deliberately WITHOUT PrivacyRequestRejected.Reason: it is the operator's audit record, written as
    // working shorthand and never the person's to read, and a field this record does not declare cannot
    // be put into a message by accident.
    //
    // ResolvedBy IS declared, as of #4619, and the distinction is worth stating because the original
    // omission lumped the two together. Reason is PROSE about this person's request; ResolvedBy is a
    // resolver identity — an operator's name or a `system:` marker — and it is read here to decide
    // WHETHER to send, never to compose what is sent. The automated export path discharges the request
    // itself and has already sent the person the message that carries their archive; without this, the
    // same minute brings a second one saying the request is closed.
    //
    // Nullable on purpose, against the usual rule: this is a system boundary (JSON off a database row),
    // and the whole point is to be able to SEE an absent member rather than receive a default for it.
    private sealed record PrivacyRequestResolvedPayload(
        GuidValue? ActorId,
        GuidValue? RequestId,
        PrivacyRequestType? RequestType,
        string? ResolvedBy,
        DateTimeOffset ResolvedAtUtc);

    private sealed record GuidValue(Guid Value);
}
