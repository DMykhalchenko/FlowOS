using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Privacy;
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
    private readonly ILogger _logger;

    protected PrivacyRequestResolvedNotificationHandler(
        RequestNotificationHandler requestNotification,
        ILogger logger)
    {
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public abstract string EventType { get; }

    /// <summary>
    /// The notification type for this outcome and this obligation, or null for a request type this
    /// handler has no message for.
    /// </summary>
    protected abstract string? TemplateKeyFor(PrivacyRequestType requestType);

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

        var templateKey = TemplateKeyFor(payload.RequestType.Value);
        if (templateKey is null)
        {
            // A request type added to the enum without a message for it. Logged rather than thrown: an
            // outbox row that throws is redelivered forever, and no retry will write the missing template.
            _logger.LogWarning(
                "Privacy request {RequestId} resolved as {RequestType}, which {EventType} has no notification for — the subject was not told.",
                payload.RequestId.Value, payload.RequestType, EventType);
            return;
        }

        var recipient = RecipientRef.ForActor(payload.ActorId.Value).ToString();
        var correlationKey = payload.RequestId.Value.ToString();

        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        TenantId.Platform, channel, templateKey, recipient, correlationKey),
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

    // Deliberately WITHOUT PrivacyRequestRejected.Reason and without ResolvedBy: neither is the person's
    // to read, and a field this record does not declare cannot be put into a message by accident.
    // Nullable on purpose, against the usual rule: this is a system boundary (JSON off a database row),
    // and the whole point is to be able to SEE an absent member rather than receive a default for it.
    private sealed record PrivacyRequestResolvedPayload(
        GuidValue? ActorId, GuidValue? RequestId, PrivacyRequestType? RequestType, DateTimeOffset ResolvedAtUtc);

    private sealed record GuidValue(Guid Value);
}
