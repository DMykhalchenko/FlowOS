// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Notifications.Domain.Entities;

public sealed class NotificationRequest : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];
    // AUD-NOTI-013 / #8689 — idempotent only inside ONE loaded instance: the set is not stored and the row has no concurrency token. The guarantee is
    // that one dispatcher per channel serialises the attempts on a row, and a row closed by an earlier save refuses the next one by its state
    // (NotificationAttemptSerialisationTests). Persisting the keys needs the digest key `{Id}:digest` to change first (AUD-NOTI-020).
    private readonly HashSet<string> _processedAttemptKeys = new(StringComparer.OrdinalIgnoreCase);

    public NotificationId Id { get; private set; }
    // Nullable, EF-mapped storage — null only for a notification of a class with no studio (DEC-366, chain of #7393). The same shape as
    // ActOccurrence.TenantIdOrNull (DEC-364) and Booking.TenantIdOrNull (DEC-119).
    public TenantId? TenantIdOrNull { get; private set; }

    // The view every tenant-scoped consumer reads, which is every consumer today: nothing creates a request with no tenant yet (Create still
    // takes a TenantId), so this cannot throw. It throws loudly — rather than returning a default tenant — for the studio-less request the later
    // slices will create, so a consumer that has not been made null-aware fails visibly instead of writing under the wrong tenant.
    [JsonIgnore]
    public TenantId TenantId => TenantIdOrNull
        ?? throw new InvalidOperationException("notification.tenant_id_not_applicable_for_studioless_request");

    TenantId? INullableTenantOwned.TenantId => TenantIdOrNull;
    public NotificationChannel Channel { get; private set; }
    public string TemplateKey { get; private set; } = string.Empty;
    public string RecipientRef { get; private set; } = string.Empty;
    public string CorrelationKey { get; private set; } = string.Empty;
    public NotificationDeliveryStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public DateTimeOffset? DeliveredAtUtc { get; private set; }
    public DateTimeOffset? FailedAtUtc { get; private set; }
    public string? FailureCode { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public int RetryCount { get; private set; }

    // #3672 — is another delivery attempt coming? `Status == Failed` alone cannot answer that: it is set on
    // EVERY failed attempt, retryable or not, so a row reading `Failed` may be a minute from succeeding.
    // Whether it is the LAST attempt depends on a per-channel retry ceiling that lives in the Web workers
    // (Telegram 3, Email 5) and is invisible from here — so no reader could derive this, and any surface
    // trying would have to hard-code both numbers and drift from them.
    //
    // The dispatcher already knows: it passes `willRetry` into MarkFailed and, until now, that truth went
    // only into the domain event and was discarded from the row. That is why the notification centre could
    // not tell a dead delivery from a live one and showed both as ordinary notifications (#3672) — the
    // information existed at the moment of failure and nothing kept it.
    //
    // False on a row that never failed, which is why the terminal question is asked as
    // `Status == Failed && !WillRetry` rather than off this flag alone.
    public bool WillRetry { get; private set; }

    // DEC-305 (#7559) «Відкинути»: an operator stopped a failed delivery for good. The row stays Failed with no further attempt,
    // like any terminal failure; the stamp only takes it off the operator's «Не доставлено» list. Not a status of its own on
    // purpose: every reader of Failed (the recipient's own delivery line, the counts) must keep reading it as a failure.
    public DateTimeOffset? DiscardedAtUtc { get; private set; }
    public bool IsRead { get; private set; }
    public DateTimeOffset? ReadAtUtc { get; private set; }

    // D15-W6 «Сховати» (#8762 layer 11): the recipient took it off their list. A hidden request is also read, so it is neither shown nor counted; it is hidden, not deleted — delivery
    // history and the audit trail keep it.
    public DateTimeOffset? HiddenAtUtc { get; private set; }

    // #2861 — quiet hours. When set, a channel dispatch is held until this instant; null delivers as soon as
    // due. Timing only — the record is created regardless (the in-app centre shows it immediately), so this
    // never affects the in-app surface, only when Email/Telegram go out.
    public DateTimeOffset? DeferUntilUtc { get; private set; }

    // #2862 — digest batching. A digest-eligible notification is held (DeferUntilUtc = next cadence boundary)
    // AND flagged so the normal per-item dispatch workers skip it and the digest worker batches it into one
    // message. Never changes the in-app record — the item still shows individually there.
    public bool IsDigest { get; private set; }

    // #3890 — captured at REQUEST time, from whatever the raising domain event already carried, rather
    // than resolved at dispatch time. Immutable afterward, like RequestedAtUtc: a channel resolver reads
    // it as-of the moment the notification was requested, never as-of the moment it happens to send.
    //
    // With exactly one exception, and it is a data-handling rule rather than a modelling one:
    // ForgetRecipientAddress() drops NotificationParameterKeys.RecipientAddress, PushTitle and PushBody once
    // delivery is over (#3915, D52-X30). Nothing else is ever removed, and nothing is ever added.
    public IReadOnlyDictionary<string, string> Parameters { get; private set; } = ImmutableDictionary<string, string>.Empty;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private NotificationRequest() { }

    private NotificationRequest(
        NotificationId id,
        TenantId? tenantId,
        NotificationChannel channel,
        string templateKey,
        string recipientRef,
        string correlationKey,
        DateTimeOffset requestedAtUtc,
        DateTimeOffset? deferUntilUtc,
        bool isDigest,
        IReadOnlyDictionary<string, string> parameters)
    {
        Id = id;
        TenantIdOrNull = tenantId;
        Channel = channel;
        TemplateKey = templateKey;
        RecipientRef = recipientRef;
        CorrelationKey = correlationKey;
        RequestedAtUtc = requestedAtUtc;
        DeferUntilUtc = deferUntilUtc;
        IsDigest = isDigest;
        Parameters = parameters;
        Status = NotificationDeliveryStatus.Requested;
    }

    public static NotificationRequest Create(
        TenantId? tenantId,
        NotificationChannel channel,
        string templateKey,
        string recipientRef,
        string correlationKey,
        bool channelConfigured,
        bool duplicateRequest,
        DateTimeOffset? deferUntilUtc = null,
        bool isDigest = false,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientRef);
        // Not ThrowIfNullOrWhiteSpace: not every template correlates to a business entity (e.g. a
        // broadcast schedule/booking-list nudge), and for those the UI legitimately sends "" — the
        // column is NOT NULL but not NOT-EMPTY, and the (recipient, correlation, channel, template)
        // dedup tuple works the same whether correlationKey is "" or a real ref (#4009).
        ArgumentNullException.ThrowIfNull(correlationKey);

        // DEC-366 — no studio means no CRM: a `client:` ref is a studio's row for a person and cannot be addressed without it.
        if (tenantId is null && !(FlowOS.Modules.Notifications.Domain.ValueObjects.RecipientRef.TryParse(recipientRef, out var recipient) && recipient.IsActor))
            throw new InvalidOperationException("notification.studio_less_requires_actor_recipient");

        if (!channelConfigured)
            throw new InvalidOperationException("notification.channel_not_configured");

        if (duplicateRequest)
            throw new InvalidOperationException("notification.duplicate_request");

        var requestedAtUtc = DateTimeOffset.UtcNow;
        var resolvedParameters = parameters ?? ImmutableDictionary<string, string>.Empty;
        var notification = new NotificationRequest(
            NotificationId.New(), tenantId, channel, templateKey, recipientRef, correlationKey, requestedAtUtc,
            deferUntilUtc, isDigest, resolvedParameters);

        // #4077 — the ANNOUNCEMENT carries no parameters at all, not just no address (see NotificationRequested
        // itself for the rule and why).
        notification.AddDomainEvent(new NotificationRequested(
            tenantId, notification.Id, channel, templateKey, recipientRef, requestedAtUtc, correlationKey));

        // #3679 — an in-app notification is delivered by EXISTING. There is no transport, no dispatcher and
        // no failure mode: the row is the notification, and the moment it is committed the person can open
        // the centre and read it. Leaving it Requested would mean carrying a status that nothing can ever
        // advance — which is precisely how the old Messenger channel behaved, and how #3672's centre came to
        // show delivery states that no longer meant anything.
        //
        // `Requested → Sent` is set here rather than at render time on purpose: marking it on display would
        // make a read path write, and the thing a render could honestly record — "this person looked at it"
        // — is what `IsRead` already carries. Two markers, two questions: `Sent` says it reached them,
        // `IsRead` says they engaged with it.
        if (channel == NotificationChannel.InApp)
        {
            notification.Status = NotificationDeliveryStatus.Sent;
            notification.DeliveredAtUtc = requestedAtUtc;
        }

        return notification;
    }

    public bool MarkSent(string attemptKey, string providerMessageId, DateTimeOffset deliveredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attemptKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerMessageId);

        if (!_processedAttemptKeys.Add(attemptKey)) return false;
        if (IsDeliveryClosed) return false;

        Status = NotificationDeliveryStatus.Sent;
        DeliveredAtUtc = deliveredAtUtc;
        FailedAtUtc = null;
        FailureCode = null;
        // Cleared with the rest of the failure state: a delivery that eventually succeeded must not leave
        // behind a flag saying an attempt is still owed (#3672).
        WillRetry = false;
        ProviderMessageId = providerMessageId;

        // Delivery is over for this row — it is Sent and MarkSent/MarkFailed both refuse a Sent row —
        // so a captured address has done its whole job (#3915).
        ForgetRecipientAddress();

        AddDomainEvent(new NotificationSent(TenantIdOrNull, Id, Channel, deliveredAtUtc, providerMessageId, attemptKey));
        return true;
    }

    public bool MarkFailed(string attemptKey, string failureCode, DateTimeOffset failedAtUtc, bool willRetry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attemptKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        if (!_processedAttemptKeys.Add(attemptKey)) return false;
        // Undeliverable is terminal (#8683): there was never an address to retry against, and a Failed
        // row with WillRetry would be picked up by GetDueForDeliveryAsync again.
        if (IsDeliveryClosed) return false;

        Status = NotificationDeliveryStatus.Failed;
        FailedAtUtc = failedAtUtc;
        FailureCode = failureCode;
        RetryCount += 1;
        // #3672 — kept on the row, not only announced in the event below. A reader of this notification
        // cannot otherwise tell "failed, trying again" from "failed for good", and the person the
        // notification is FOR is exactly such a reader.
        WillRetry = willRetry;

        // No further attempt is coming, so nothing will read the captured address again (#3915). Kept
        // while `willRetry` is true — dropping it there would strand the very delivery it exists for.
        if (!willRetry)
            ForgetRecipientAddress();

        AddDomainEvent(new NotificationFailed(TenantIdOrNull, Id, Channel, failureCode, failedAtUtc, attemptKey, RetryCount, willRetry));
        return true;
    }

    // #6412 — the recipient is known, but nothing at all reaches them on this channel: no address to
    // send to, ever, not a transport that rejected one. Distinct from MarkFailed because there is no
    // retry verdict to carry — WillRetry is unconditionally false and RetryCount does not move, since
    // this is not a failed ATTEMPT, it is the absence of anywhere to attempt.
    public bool MarkUndeliverable(string attemptKey, string reasonCode, DateTimeOffset occurredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attemptKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (!_processedAttemptKeys.Add(attemptKey)) return false;
        if (IsDeliveryClosed) return false;

        Status = NotificationDeliveryStatus.Undeliverable;
        FailedAtUtc = occurredAtUtc;
        FailureCode = reasonCode;
        WillRetry = false;

        // No further attempt is EVER coming — there is no address for one to reach (#3915's rule, the
        // same conclusion MarkFailed reaches only when willRetry is false).
        ForgetRecipientAddress();

        AddDomainEvent(new NotificationUndeliverable(TenantIdOrNull, Id, Channel, reasonCode, occurredAtUtc, attemptKey));
        return true;
    }

    /// <summary>
    /// DEC-305 «Повторити зараз»: one more attempt now, on a delivery that failed. The dispatcher resolves the address again
    /// (a corrected number or a re-linked bot is the usual reason to ask), and the attempt count is kept, so a failure of this
    /// attempt is recorded like any other.
    /// </summary>
    public void RetryByOperator(PlatformActorId operatorId, string reason, DateTimeOffset now)
    {
        var why = RequireOperatorReason(reason);
        RequireOperatorActionable();

        // A web push carries its own lines, and they are dropped with the address once no attempt is coming (#3915): a retry
        // would send an empty push.
        if (Channel == NotificationChannel.WebPush && !Parameters.ContainsKey(NotificationParameterKeys.PushBody))
            throw new InvalidOperationException("notification.retry_content_gone");

        Status = NotificationDeliveryStatus.Requested;
        WillRetry = false;
        DeferUntilUtc = null;
        AddDomainEvent(new NotificationRetriedByOperator(TenantIdOrNull, Id, Channel, operatorId, why, now));
    }

    /// <summary>DEC-305 «Відкинути»: a failed delivery with no attempt coming leaves the operator's list. The in-app record is untouched.</summary>
    public void DiscardByOperator(PlatformActorId operatorId, string reason, DateTimeOffset now)
    {
        var why = RequireOperatorReason(reason);
        RequireOperatorActionable();

        // The row is already terminal (no retry coming, address dropped by MarkFailed); the stamp is the whole change.
        DiscardedAtUtc = now;
        AddDomainEvent(new NotificationDiscardedByOperator(TenantIdOrNull, Id, Channel, operatorId, why, now));
    }

    // DEC-306: an operator action goes to the audit with its reason; without one it is not started.
    private static string RequireOperatorReason(string reason) =>
        string.IsNullOrWhiteSpace(reason) ? throw new InvalidOperationException("notification.operator_reason_required") : reason.Trim();

    private void RequireOperatorActionable()
    {
        if (Status != NotificationDeliveryStatus.Failed || DiscardedAtUtc is not null || IsErased)
            throw new InvalidOperationException("notification.not_failed");

        // A row the dispatcher will retry is still its own: the sweep may load it in the same instant, and with no concurrency token
        // on this row one of the two writes would silently overwrite the other (Tesseract's review of #11951). The operator acts once
        // the dispatcher has given up.
        if (WillRetry)
            throw new InvalidOperationException("notification.retry_pending");
    }

    /// <summary>
    /// Drops <see cref="NotificationParameterKeys.RecipientAddress"/>, <see cref="NotificationParameterKeys.PushTitle"/> and <see cref="NotificationParameterKeys.PushBody"/> once delivery is over.
    /// </summary>
    /// <remarks>
    /// The one exception to "Parameters is immutable after Create", and it is narrow on purpose: a
    /// captured address is personal data held for a single job — reaching someone whose account may no
    /// longer exist — and a notification row is not a place to keep it once that job is done (#3915). No
    /// other key is touched, because every other key IS template data and a message re-read later must
    /// still render.
    /// </remarks>
    private void ForgetRecipientAddress() => Parameters = WithoutRecipientAddress(Parameters);

    // #3942 — `parameters` can arrive null despite the non-nullable annotation: EF Core does not invoke a
    // value converter for a NULL provider column by default, so a row whose `parameters` column is NULL
    // (pre-#3890 rows, or any row the write-side bug this fix also closes had already persisted that way)
    // materializes with Parameters == null, bypassing the entity's own "never null" contract. Guarded here
    // because it's the path MarkFailed/MarkSent both go through — NOT because it's the only place Parameters
    // is read: EmailNotificationDispatchWorker and its Messenger/Telegram counterparts read the property
    // directly too. What actually closes those off is the write-side fix + backfill migration below, which
    // stop NULL from reaching the column at all; this guard is this entity's own second line of defence.
    private static IReadOnlyDictionary<string, string> WithoutRecipientAddress(IReadOnlyDictionary<string, string> parameters)
        => parameters is not null && parameters.Keys.Any(DeliveryOnlyKeys.Contains)
            ? parameters
                .Where(pair => !DeliveryOnlyKeys.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value)
            : parameters ?? ImmutableDictionary<string, string>.Empty;

    // What the row holds for the delivery and no longer (#3915, D52-X30): the captured address, and the sender and the start of the text a push of a message shows — a copy of what a person wrote,
    // which must not outlive the push (the author's erasure redacts the message, and this copy would otherwise stay behind).
    private static readonly HashSet<string> DeliveryOnlyKeys =
        [NotificationParameterKeys.RecipientAddress, NotificationParameterKeys.PushTitle, NotificationParameterKeys.PushBody];

    public const string ErasedRecipientPrefix = "erased:";

    // Delivery is still ahead: a dispatcher will read RecipientRef and the captured address, so erasing them now would turn the
    // deletion-confirmation mail of the very request that triggered the erasure into a failure. An in-app row has no dispatcher.
    public bool IsDeliveryInFlight =>
        Channel != NotificationChannel.InApp
        && (Status == NotificationDeliveryStatus.Requested || (Status == NotificationDeliveryStatus.Failed && WillRetry));

    // #8685, data-retention.md → Notifications ruling: anonymise in place. The recipient becomes a placeholder that belongs to THIS
    // row alone (never one shared value: it would collide with ux_notification_requests_inapp_correlation as soon as two erased
    // recipients shared a fan-out), and everything that can name a person goes — the parameters (names, notes, the captured address)
    // and the provider's correlator. Channel, template, status, timestamps and FailureCode stay for delivery debugging.
    // False when the row is already erased or its delivery is still in flight, so a redelivery of the erasure changes nothing.
    public bool Anonymise()
    {
        if (IsErased || IsDeliveryInFlight)
            return false;

        RecipientRef = ErasedRecipientPrefix + Id.Value;
        Parameters = ImmutableDictionary<string, string>.Empty;
        ProviderMessageId = null;
        return true;
    }

    // #8685 - the erasure of a SUBJECT (a CRM client) as against a recipient: the row stays addressed to the host, but the client's name
    // and any free text they wrote go. The name becomes a dash rather than disappearing, because a template that lists `Name` among its
    // required keys would otherwise fail the delivery of a mail that is still in flight. False when the row is not about this client
    // (or already scrubbed), so a redelivery changes nothing.
    public bool ScrubSubject(Guid clientId)
    {
        if (Parameters is null
            || !Parameters.TryGetValue(NotificationParameterKeys.SubjectClientId, out var subject)
            || !string.Equals(subject, clientId.ToString(), StringComparison.OrdinalIgnoreCase))
            return false;

        Parameters = Parameters
            .Where(pair => pair.Key is not (NotificationParameterKeys.SubjectClientId or "Note"))
            .ToDictionary(pair => pair.Key, pair => pair.Key == "Name" ? "—" : pair.Value);
        return true;
    }

    // #7486 / DEC-277 item 5 — the host merged two clients: a notification ABOUT the retired client (a host-addressed row whose parameters name it as the
    // subject) now names the survivor, so the erasure of the survivor (ScrubSubject, ClientDataErased) still finds it. The retired client is a tombstone that is
    // never erased, so leaving the key there would strand the row. The displayed `Name` is not rewritten: it is what the row said when it was written. False when
    // the row is not about the retired client, so a redelivery changes nothing.
    public bool RepointSubjectClient(Guid retiredClientId, Guid survivorClientId)
    {
        if (Parameters is null
            || !Parameters.TryGetValue(NotificationParameterKeys.SubjectClientId, out var subject)
            || !string.Equals(subject, retiredClientId.ToString(), StringComparison.OrdinalIgnoreCase))
            return false;

        Parameters = Parameters.ToDictionary(pair => pair.Key, pair => pair.Key == NotificationParameterKeys.SubjectClientId ? survivorClientId.ToString() : pair.Value);
        return true;
    }

    // #7486 — a request still to be SENT to the retired client goes to the survivor instead: the tombstone has no address, so the delivery would fail. Only a
    // request whose delivery is ahead moves (a delivered row is history, and an in-app row has no dispatcher); an erased row never does. False otherwise,
    // so a redelivery changes nothing.
    public bool MoveUndeliveredRecipient(string fromRecipientRef, string toRecipientRef)
    {
        if (IsErased || !IsDeliveryInFlight || !string.Equals(RecipientRef, fromRecipientRef, StringComparison.OrdinalIgnoreCase))
            return false;

        RecipientRef = toRecipientRef;
        return true;
    }

    public bool IsErased => RecipientRef.StartsWith(ErasedRecipientPrefix, StringComparison.Ordinal);

    // #12074 — a delivery that is over stays over: Sent and Undeliverable are terminal, a row an operator discarded has left the
    // list, and an erased row must raise nothing more about a person. A late provider confirmation or a retry of the dispatcher
    // finds one of these and changes nothing — the same set RequireOperatorActionable refuses.
    private bool IsDeliveryClosed =>
        Status is NotificationDeliveryStatus.Sent or NotificationDeliveryStatus.Undeliverable
        || DiscardedAtUtc is not null
        || IsErased;

    public void MarkRead(DateTimeOffset readAtUtc)
    {
        if (IsRead) return;
        IsRead = true;
        ReadAtUtc = readAtUtc;
    }

    public void Hide(DateTimeOffset hiddenAtUtc)
    {
        MarkRead(hiddenAtUtc);
        HiddenAtUtc ??= hiddenAtUtc;
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
