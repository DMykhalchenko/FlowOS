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
// Platform-scoped but ACTOR-LESS: deliberately NOT IPlatformOwned (no PlatformActorId — the visitor
// has no account) and carries no TenantId (the message is not addressed to any studio). Same shape as
// ConversionLead, and declared the same way since #5104: IPlatformGlobal (#3540/#3554) is the marker for
// belonging to the platform itself, and PlatformGlobalScopeTests then holds this aggregate to it.
public sealed class FeedbackSubmission : IHasDomainEvents, IPlatformGlobal
{
    // Column caps, enforced here AND used by the EF mapping so the two never drift — see ConversionLead
    // for why a domain guard beats letting an over-length value surface only as a DbUpdateException.
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 256;
    public const int MaxMessageLength = 4000;

    private readonly List<object> _domainEvents = [];

    public FeedbackSubmissionId Id { get; private set; }
    public string? Name { get; private set; }
    public Email? Email { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public AttributionInfo? Attribution { get; private set; }
    public DateTimeOffset SubmittedAtUtc { get; private set; }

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

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private FeedbackSubmission() { }

    private FeedbackSubmission(
        FeedbackSubmissionId id,
        string? name,
        Email? email,
        string message,
        AttributionInfo? attribution,
        DateTimeOffset now)
    {
        Id = id;
        Name = name;
        Email = email;
        Message = message;
        Attribution = attribution;
        SubmittedAtUtc = now;
        Status = FeedbackSubmissionStatus.New;
    }

    public static FeedbackSubmission Capture(
        string? name,
        string? email,
        string? message,
        AttributionInfo? attribution,
        DateTimeOffset now)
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

        var submission = new FeedbackSubmission(
            FeedbackSubmissionId.New(), trimmedName, parsedEmail, trimmedMessage, attribution, now);

        submission._domainEvents.Add(new FeedbackSubmissionCaptured(
            submission.Id, trimmedName, parsedEmail, trimmedMessage, now));
        return submission;
    }

    public void Start()
    {
        if (Status is not FeedbackSubmissionStatus.New)
            throw new InvalidOperationException("feedback.invalid_transition");

        Status = FeedbackSubmissionStatus.InProgress;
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
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
