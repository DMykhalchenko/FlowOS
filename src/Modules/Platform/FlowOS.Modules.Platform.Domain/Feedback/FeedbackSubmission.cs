// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Feedback;

// A public, unauthenticated message left through the /feedback form (#4153) — a bug report, a
// suggestion, a reaction. Unlike ConversionLead, it carries no locale key and makes no promise of a
// reply, so there is no dedupe rule: two genuine messages are two rows, not a collision.
//
// Platform-scoped and NOT IPlatformOwned: the message belongs to the platform itself, not to any studio
// (no TenantId) and not to whoever sent or resolved it. Same shape as ConversionLead, declared the same
// way since #5104: IPlatformGlobal (#3540/#3554) is the marker for belonging to the platform itself, and
// PlatformGlobalScopeTests then holds this aggregate to it.
//
// Two nullable PlatformActorId fields do appear here — ResolvedBy and SubmittedBy — and neither makes the
// aggregate owned: both are nullable, absent by default, and name who ACTED, never whose this IS. Each is a
// named per-member exception on PlatformGlobalScopeTests.DeclaredAuditAttributionExceptions. ResolvedBy is
// operator audit attribution (which operator closed the message, #6022/DEC-142). SubmittedBy is a different
// kind the guard's mechanism also covers: a submitter REACH-BACK reference (DEC-160/#6975) — the sole,
// functional record of an authenticated submitter who opted in to be notified, not an operator-audit
// denormalization. A submission is still not OWNED by its submitter: they cannot read it back, edit or
// delete it; the field exists only so #6977 can reach them once.
public sealed class FeedbackSubmission : IHasDomainEvents, IPlatformGlobal
{
    // Column caps, enforced here AND used by the EF mapping so the two never drift — see ConversionLead
    // for why a domain guard beats letting an over-length value surface only as a DbUpdateException.
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 256;
    public const int MaxMessageLength = 4000;
    public const int MaxScreenLength = 200;
    public const int MaxAppVersionLength = 64;
    public const int MaxTraceIdLength = 64;
    public const int MaxReplyLength = 2000;

    private readonly List<object> _domainEvents = [];

    public FeedbackSubmissionId Id { get; private set; }
    public string? Name { get; private set; }
    public Email? Email { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public AttributionInfo? Attribution { get; private set; }
    public DateTimeOffset SubmittedAtUtc { get; private set; }

    // DEC-328 D38-F1 — what the sender says it is, and the context the system adds (the screen, the build, the TraceId that finds the
    // error in the logs). All optional: an older caller, or a sender who is not on a screen, leaves them empty.
    public FeedbackKind Kind { get; private set; }
    public string? Screen { get; private set; }
    public string? AppVersion { get; private set; }
    public string? TraceId { get; private set; }

    // DEC-328 K-F1 — where the sender asked to be answered. Email needs an address on the message; None and Unspecified need nothing.
    public FeedbackReplyChannel ReplyChannel { get; private set; }

    // DEC-322 / DEC-328 K-F2 — the space the message is about, when the form was opened from one (a page of the space, a booking, a receipt),
    // and the sender's tick that lets the operator pass the text on to it. A REFERENCE, not ownership: the message stays platform-global, and
    // the space never reads it back — an operator hands it over (HandOver) and the space is told. The tick without a space makes no sense, so
    // the aggregate refuses it; the form only offers it when the context came as a parameter.
    public Guid? ContextSpaceId { get; private set; }
    public bool HandOverAllowed { get; private set; }
    public DateTimeOffset? HandedOverAtUtc { get; private set; }

    // When an operator last answered the sender through the channel above. The operator's identity lives in the audit trail, not here
    // (this aggregate is platform-global and names no actor beyond the two it already carries); the text of the reply is delivered and
    // not kept — an answer is a message to a person, not triage data.
    public DateTimeOffset? RepliedAtUtc { get; private set; }

    // The number the sender is told on «Відгук надіслано» (D38-F2) and quotes when they write again. Assigned by the database
    // (an identity column), never by the aggregate: two submissions racing for the next number is the database's job to settle.
    public int Number { get; private set; }

    // #6975 / DEC-160 — an authenticated submitter who explicitly opted in to be notified when this
    // feedback is addressed (the delivery is #6977). Null for every anonymous submission and every
    // authenticated one that did not opt in — which is most, so the field is absent by default. It is a
    // forward REACH-BACK reference ("who to tell"), never ownership: the message stays platform-global
    // triage data the submitter cannot read back, edit or delete. Held as a PlatformActorId, never a raw
    // phone/email (DEC-137 §7); #6977 resolves the channel from the id at send time and nulls this out
    // once the submitter has been notified — see the class comment for why this stays IPlatformGlobal.
    //
    // #6977 / DEC-160 — this column is the SOLE copy of the id, on purpose. The feedback status events carry
    // only the submission id, not SubmittedBy; the submitter-facing handlers resolve it from here at handle
    // time (GetFeedbackSubmitterActorQuery). Copying it into an event would strand it in the never-purged
    // outbox (ADR-0015), where MarkSubmitterNotified's clear below could never reach it.
    public PlatformActorId? SubmittedBy { get; private set; }

    // #5981 — the operator's end of the message. Resolved is terminal: there is no reopen, so a message that
    // turns out to matter again is a new message. Only Resolve records who acted and when; taking a message
    // into work records the status alone. Mirrors ConversionLead's ResolvedBy/ResolvedAtUtc.
    //
    // #6022 — ResolvedBy holds the operator's PlatformActorId, never a display name: DEC-137 §7 forbids a
    // raw phone, email or Telegram id in an operator-attributed field, and Identity.Name IS a phone number
    // for a phone-keyed account (measured live in #6020).
    public FeedbackSubmissionStatus Status { get; private set; }
    public PlatformActorId? ResolvedBy { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    // #6969 — the FlowOS issue this message became, entered by the operator. A bare number: the repo is always
    // the product repo, and the app never talks to GitHub to create or verify it (creation stays
    // `flowos issue create`). Null means no issue — a message that needs no change, or not yet decided.
    // "Released" is derived from this number appearing in a published changelog entry, never stored.
    public int? LinkedIssueNumber { get; private set; }

    /// <summary>
    /// The support thread «Підтримка FlowOS» (a Conversations id, held here as a bare id — Platform does not reference that module) the text of this report was written into (#11550,
    /// D52-X41): what lets the operator's thread show the report's type, screen and TraceId and pass it on to the space. Null for a report that did not go into a thread.
    /// </summary>
    public Guid? SupportThreadId { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private FeedbackSubmission() { }

    private FeedbackSubmission(
        FeedbackSubmissionId id,
        string? name,
        Email? email,
        string message,
        AttributionInfo? attribution,
        DateTimeOffset now,
        PlatformActorId? submittedBy,
        FeedbackKind kind,
        string? screen,
        string? appVersion,
        string? traceId,
        FeedbackReplyChannel replyChannel,
        Guid? contextSpaceId,
        bool handOverAllowed)
    {
        Id = id;
        Name = name;
        Email = email;
        Message = message;
        Attribution = attribution;
        SubmittedAtUtc = now;
        SubmittedBy = submittedBy;
        Kind = kind;
        Screen = screen;
        AppVersion = appVersion;
        TraceId = traceId;
        ReplyChannel = replyChannel;
        ContextSpaceId = contextSpaceId;
        HandOverAllowed = handOverAllowed;
        Status = FeedbackSubmissionStatus.New;
    }

    public static FeedbackSubmission Capture(
        string? name,
        string? email,
        string? message,
        AttributionInfo? attribution,
        DateTimeOffset now,
        PlatformActorId? submittedBy = null,
        FeedbackKind kind = FeedbackKind.Unspecified,
        string? screen = null,
        string? appVersion = null,
        string? traceId = null,
        FeedbackReplyChannel replyChannel = FeedbackReplyChannel.Unspecified,
        Guid? contextSpaceId = null,
        bool handOverAllowed = false)
    {
        var trimmedName = name?.Trim();
        if (trimmedName is { Length: 0 })
            trimmedName = null;
        if (trimmedName is { Length: > MaxNameLength })
            throw new InvalidOperationException("feedback.name_too_long");

        Email? parsedEmail = null;
        if (!string.IsNullOrWhiteSpace(email))
        {
            if (!FlowOS.BuildingBlocks.Domain.Contact.Email.TryCreate(email, out var e))
                throw new InvalidOperationException("feedback.email_invalid");
            if (e.Value.Length > MaxEmailLength)
                throw new InvalidOperationException("feedback.email_too_long");
            parsedEmail = e;
        }

        var trimmedMessage = message?.Trim() ?? string.Empty;
        if (trimmedMessage.Length == 0)
            throw new InvalidOperationException("feedback.message_required");
        if (trimmedMessage.Length > MaxMessageLength)
            throw new InvalidOperationException("feedback.message_too_long");

        // Duplicate is the operator's word for a message, never the sender's.
        if (kind is FeedbackKind.Duplicate)
            throw new InvalidOperationException("feedback.kind_invalid");

        if (replyChannel is FeedbackReplyChannel.Email && parsedEmail is null)
            throw new InvalidOperationException("feedback.reply_channel_needs_email");

        if (contextSpaceId == Guid.Empty)
            contextSpaceId = null;
        if (handOverAllowed && contextSpaceId is null)
            throw new InvalidOperationException("feedback.hand_over_needs_context");

        var context = new[]
        {
            Trim(screen, MaxScreenLength, "feedback.screen_too_long"),
            Trim(appVersion, MaxAppVersionLength, "feedback.app_version_too_long"),
            Trim(traceId, MaxTraceIdLength, "feedback.trace_id_too_long"),
        };

        var submission = new FeedbackSubmission(
            FeedbackSubmissionId.New(), trimmedName, parsedEmail, trimmedMessage, attribution, now, submittedBy,
            kind, context[0], context[1], context[2], replyChannel, contextSpaceId, handOverAllowed);

        submission._domainEvents.Add(new FeedbackSubmissionCaptured(
            submission.Id, trimmedName, parsedEmail, trimmedMessage, now));
        return submission;
    }

    // Where an answer goes. A message from before the choice existed (Unspecified) is answered at the address it carries, if it has one.
    public FeedbackReplyChannel EffectiveReplyChannel => ReplyChannel switch
    {
        FeedbackReplyChannel.Unspecified => Email is null ? FeedbackReplyChannel.None : FeedbackReplyChannel.Email,
        var chosen => chosen,
    };

    // «Не треба» is a promise to the sender; an operator who answers anyway breaks it, so the aggregate refuses.
    public void MarkReplied(DateTimeOffset now)
    {
        if (EffectiveReplyChannel is FeedbackReplyChannel.None)
            throw new InvalidOperationException("feedback.reply_not_wanted");

        RepliedAtUtc = now;
    }

    // The operator passes the text and the error number to the space the sender named. Only with the sender's tick, and once: a second pass
    // would tell the space's hosts the same thing twice.
    public void HandOver(DateTimeOffset now)
    {
        if (!HandOverAllowed || ContextSpaceId is null)
            throw new InvalidOperationException("feedback.hand_over_not_allowed");
        if (HandedOverAtUtc is not null)
            throw new InvalidOperationException("feedback.already_handed_over");

        HandedOverAtUtc = now;
    }

    private static string? Trim(string? value, int maxLength, string tooLongKey)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;
        if (trimmed.Length > maxLength)
            throw new InvalidOperationException(tooLongKey);
        return trimmed;
    }

    public void Start()
    {
        if (Status is not FeedbackSubmissionStatus.New)
            throw new InvalidOperationException("feedback.invalid_transition");

        Status = FeedbackSubmissionStatus.InProgress;
        _domainEvents.Add(new FeedbackSubmissionStarted(Id));
    }

    public void Resolve(PlatformActorId resolvedBy, DateTimeOffset now)
    {
        // A second Resolve would overwrite ResolvedBy/ResolvedAtUtc, destroying the record of who closed
        // the message and when.
        if (Status is FeedbackSubmissionStatus.Resolved)
            throw new InvalidOperationException("feedback.invalid_transition");

        Status = FeedbackSubmissionStatus.Resolved;
        ResolvedBy = resolvedBy;
        ResolvedAtUtc = now;

        // #6977 — a message resolved with NO linked issue is the end of the line today (answered / no
        // change / declined); tell the opted-in submitter and let the handler clear SubmittedBy. A message
        // WITH a linked issue keeps SubmittedBy through Resolve — #6976's derived "released" notification is
        // what reaches that submitter and clears the id — so it raises nothing here.
        if (LinkedIssueNumber is null)
            _domainEvents.Add(new FeedbackSubmissionResolvedWithoutIssue(Id));
    }

    /// <summary>Records the thread the report's text went into. Once: a second attach with another thread is refused, and the same thread again changes nothing.</summary>
    public void AttachSupportThread(Guid threadId)
    {
        if (threadId == Guid.Empty)
            throw new InvalidOperationException("feedback.thread_invalid");
        if (SupportThreadId is { } existing && existing != threadId)
            throw new InvalidOperationException("feedback.thread_already_attached");

        SupportThreadId = threadId;
    }

    // Open messages only: a Resolved message has left the queue, and its link is what a later release
    // notification reads, so it must not change underneath that.
    public void LinkIssue(int? issueNumber)
    {
        if (Status is FeedbackSubmissionStatus.Resolved)
            throw new InvalidOperationException("feedback.invalid_transition");
        if (issueNumber is <= 0)
            throw new InvalidOperationException("feedback.issue_number_invalid");

        LinkedIssueNumber = issueNumber;

        // «У плані»: a linked issue is what puts the message in the plan, and taking the link away takes it out — back to the state it
        // came from, which is in work, since someone had to read it to plan it.
        if (issueNumber is not null && Status is FeedbackSubmissionStatus.New or FeedbackSubmissionStatus.InProgress)
            Status = FeedbackSubmissionStatus.Planned;
        else if (issueNumber is null && Status is FeedbackSubmissionStatus.Planned)
            Status = FeedbackSubmissionStatus.InProgress;

        // #6977 — only the appearance of an issue is news to the submitter; clearing the link (a null
        // number) tells nobody. Re-linking raises the event again, but the notification is correlated on the
        // submission id, so a second in-app copy is deduplicated away rather than re-sent.
        if (issueNumber is not null)
            _domainEvents.Add(new FeedbackIssueLinked(Id));
    }

    // #6977 — the delivery-confirmed clear of the reach-back id (DEC-160, AC4). Called by the submitter
    // notification handler AFTER the terminal "reviewed" notification is accepted, never from an operator
    // command: once the submitter has been told, the platform keeps no forward pointer to them. Idempotent —
    // a redelivered outbox row finds SubmittedBy already null, so the handler sends nothing twice. Raises no
    // event: the clear is bookkeeping the submitter half is done with, not a fact another context reacts to.
    public void MarkSubmitterNotified() => SubmittedBy = null;

    public void ClearDomainEvents() => _domainEvents.Clear();
}
