// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Domain.Privacy;

// A tracked, auditable record that an authenticated user requested an export or
// deletion of their own account data (#2144). Platform-scoped, not tenant-owned —
// the requester's account spans tenants (INV-PRIV-001, structural rule below).
public sealed class PrivacyRequest : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PrivacyRequestId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public PrivacyRequestType RequestType { get; private set; }
    public PrivacyRequestStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }

    // Who fulfilled or refused the request, and when — the audit trail for a GDPR obligation that is
    // discharged by a HUMAN (#3860). A string, not a PlatformActorId, matching this module's other
    // administrative records (TenantSuspended, StudioSettingsUpdated): the subject
    // of the request is already a PlatformActorId, and a second one on the same aggregate would make
    // "whose data" and "who acted" indistinguishable at every call site.
    public string? ResolvedBy { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }
    public string? ResolutionNote { get; private set; }

    // Where the export actually landed — a link or reference the operator produced it to, out of band
    // (#4533). Set only on a completed DataExport; null on every other request, including a completed
    // AccountDeletion, where "the data is gone" is the artefact.
    public string? ArtifactReference { get; private set; }

    // #3915 — when the platform administrators were last actually TOLD about this request, as opposed to
    // when the event announcing it was published. The two are not the same fact, and the gap between them
    // is the hole this field closes: an arrival alert raised while no account held a platform admin role
    // reached nobody, the outbox row was stamped handled, and a role granted the next day re-surfaced
    // nothing. Null means "nobody has been told yet" — the state of every request that predates the
    // #3883 consumers, which is why the sweep that reads this needs no backfill migration.
    public DateTimeOffset? AdministratorsAlertedAtUtc { get; private set; }

    // #4621 — when this request was escalated for being close to the promised fulfilment deadline, as
    // opposed to the routine reminder cadence above. A separate field rather than a derived age test,
    // because the escalation must fire ONCE: the notification module's duplicate guard is not equally
    // strong on both channels — the email index only counts a still-Requested row, so a second attempt
    // after the first was sent produces a second email — and the routine reminder would otherwise
    // re-attempt the escalation on every window for the rest of the request's life. Null means "not
    // escalated yet", which is the correct value for every existing row.
    public DateTimeOffset? EscalatedAtUtc { get; private set; }

    // #13553 — when the spaces of the account were last reminded of this deletion request by the operator.
    public DateTimeOffset? SpacesRemindedAtUtc { get; private set; }

    private readonly List<PrivacyRequestStep> _steps = [];

    // DEC-303 (D34-P2, #7556) — the account-deletion request is steps with a state, an actor and a time. The list is
    // append/update only and every change goes to the audit through the application command that makes it (DEC-306).
    public IReadOnlyList<PrivacyRequestStep> Steps => _steps;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private PrivacyRequest() { }

    private PrivacyRequest(PrivacyRequestId id, PlatformActorId actorId, PrivacyRequestType requestType, DateTimeOffset now)
    {
        Id = id;
        ActorId = actorId;
        RequestType = requestType;
        Status = PrivacyRequestStatus.Requested;
        RequestedAtUtc = now;
    }

    // INV-PRIV-001 (at most one Requested request per (ActorId, RequestType)) is a
    // cross-row rule the aggregate cannot see on its own — enforced by the application
    // handler checking the repository before calling this factory, plus a DB-level
    // partial unique index as the hard backstop (mirrors ConnectPaymentProvider's shape).
    public static PrivacyRequest Request(PlatformActorId actorId, PrivacyRequestType requestType, DateTimeOffset now)
    {
        var request = new PrivacyRequest(PrivacyRequestId.New(), actorId, requestType, now);

        request._domainEvents.Add(requestType switch
        {
            PrivacyRequestType.DataExport => new DataExportRequested(actorId, request.Id, now),
            PrivacyRequestType.AccountDeletion => new AccountDeletionRequested(actorId, request.Id, now),
            PrivacyRequestType.DataCorrection => new DataCorrectionRequested(actorId, request.Id, now),
            _ => throw new InvalidOperationException("privacy.unknown_request_type"),
        });

        return request;
    }

    /// <summary>
    /// The platform administrators were told this request is waiting — at least one of them, on at least
    /// one channel.
    /// </summary>
    /// <remarks>
    /// <para>Called only when somebody was ACTUALLY notified. An alert into an empty room must leave this
    /// null, because that is the state the periodic sweep reads to find requests nobody has heard about
    /// yet; recording the attempt instead of the outcome would silence the sweep for exactly the case it
    /// exists for.</para>
    ///
    /// <para>Not restricted to a <see cref="PrivacyRequestStatus.Requested"/> request the way
    /// <see cref="Resolve"/> is: this records that a message went out, and a message can be in flight
    /// while an operator resolves the row. Refusing here would turn a harmless race into an exception in
    /// a background worker. Nothing downstream reads it on a resolved request.</para>
    /// </remarks>
    public void MarkAdministratorsAlerted(DateTimeOffset now) => AdministratorsAlertedAtUtc = now;

    /// <summary>
    /// The platform administrators were escalated to about this request approaching the fulfilment
    /// deadline — at least one of them, on at least one channel (#4621).
    /// </summary>
    /// <remarks>
    /// <para>Stamps <see cref="AdministratorsAlertedAtUtc"/> as well, because an escalation IS the
    /// administrators being told: leaving it unstamped would let the routine reminder page the same
    /// people about the same request the same day, and two messages arriving together read as a
    /// duplicate rather than as an escalation.</para>
    ///
    /// <para>Called only when somebody was ACTUALLY notified, and unrestricted by status for the same
    /// reasons as <see cref="MarkAdministratorsAlerted"/>.</para>
    /// </remarks>
    public void MarkEscalated(DateTimeOffset now)
    {
        EscalatedAtUtc = now;
        AdministratorsAlertedAtUtc = now;
    }

    // Identity is confirmed → the data is found → the spaces are notified (N of M) → execute. The deletion is irreversible, so
    // each step requires the one before it, and the execution requires all three.
    public void ConfirmIdentity(string actor, DateTimeOffset now)
    {
        RequireOpenDeletion(actor);
        if (StepOf(PrivacyRequestStepKind.Confirmed) is not null)
            throw new InvalidOperationException("privacy.step_already_done");

        _steps.Add(new PrivacyRequestStep(PrivacyRequestStepKind.Confirmed, actor, now, 1, 1));
    }

    public void RecordFound(string actor, DateTimeOffset now)
    {
        RequireOpenDeletion(actor);
        RequireDone(PrivacyRequestStepKind.Confirmed);
        if (StepOf(PrivacyRequestStepKind.Found) is not null)
            throw new InvalidOperationException("privacy.step_already_done");

        _steps.Add(new PrivacyRequestStep(PrivacyRequestStepKind.Found, actor, now, 1, 1));
    }

    // The count moves forward only: «2 of 5» then «5 of 5». A smaller number than the one already recorded is a stale write.
    public void RecordSpacesNotified(string actor, int notified, int total, DateTimeOffset now)
    {
        RequireOpenDeletion(actor);
        RequireDone(PrivacyRequestStepKind.Found);
        if (total < 0 || notified < 0 || notified > total)
            throw new InvalidOperationException("privacy.step_count_invalid");

        var current = StepOf(PrivacyRequestStepKind.SpacesNotified);
        if (current is not null && (notified < current.Done || total < current.Total))
            throw new InvalidOperationException("privacy.step_count_regressed");

        var step = new PrivacyRequestStep(PrivacyRequestStepKind.SpacesNotified, actor, now, notified, total);
        _steps.RemoveAll(x => x.Kind == PrivacyRequestStepKind.SpacesNotified);
        _steps.Add(step);
    }

    /// <summary>
    /// The operator reminds the spaces of the account that the person asked to be deleted (#13553). Once a day, by the Kyiv calendar:
    /// every press is a letter to every owner and administrator.
    /// </summary>
    public void RemindSpaces(string actor, DateTimeOffset now)
    {
        RequireOpenDeletion(actor);
        RequireDone(PrivacyRequestStepKind.Found);
        if (RemindedOnSameDay(SpacesRemindedAtUtc, now))
            throw new InvalidOperationException("privacy.reminder_already_sent_today");

        SpacesRemindedAtUtc = now;
        _domainEvents.Add(new PrivacySpacesReminded(ActorId, Id, RequestedAtUtc, now));
    }

    public static bool RemindedOnSameDay(DateTimeOffset? remindedAtUtc, DateTimeOffset now)
    {
        if (remindedAtUtc is not { } reminded)
            return false;

        var zone = TimeZoneInfo.FindSystemTimeZoneById(Tenant.DefaultTimeZoneId);
        return TimeZoneInfo.ConvertTime(reminded, zone).Date >= TimeZoneInfo.ConvertTime(now, zone).Date;
    }

    /// <summary>
    /// The person withdraws their own account-deletion request, and only before the spaces are told (DEC-326): once the first space
    /// has been notified the request is no longer theirs alone to take back.
    /// </summary>
    public void Cancel(DateTimeOffset now)
    {
        if (RequestType != PrivacyRequestType.AccountDeletion)
            throw new InvalidOperationException("privacy.cancel_only_deletion");

        if (Status is not PrivacyRequestStatus.Requested)
            throw new InvalidOperationException("privacy.request_already_resolved");

        if (StepOf(PrivacyRequestStepKind.SpacesNotified) is not null || SpacesRemindedAtUtc is not null)
            throw new InvalidOperationException("privacy.cancel_after_spaces_notified");

        Status = PrivacyRequestStatus.Cancelled;
        _domainEvents.Add(new PrivacyRequestCancelled(ActorId, Id, now));
    }

    public bool AllStepsBeforeDeletionDone =>
        StepOf(PrivacyRequestStepKind.Confirmed) is not null
        && StepOf(PrivacyRequestStepKind.Found) is not null
        && StepOf(PrivacyRequestStepKind.SpacesNotified) is { } notified && notified.IsComplete;

    /// <summary>
    /// The irreversible step, which opens only after all the others (DEC-303). Completes the request and records who ran it.
    /// </summary>
    public void ExecuteDeletion(string actor, string? note, DateTimeOffset now)
    {
        RequireOpenDeletion(actor);
        if (!AllStepsBeforeDeletionDone)
            throw new InvalidOperationException("privacy.steps_incomplete");

        _steps.Add(new PrivacyRequestStep(PrivacyRequestStepKind.Executed, actor, now, 1, 1));
        Complete(actor, note, now);
    }

    private PrivacyRequestStep? StepOf(PrivacyRequestStepKind kind) => _steps.Find(x => x.Kind == kind);

    private void RequireDone(PrivacyRequestStepKind kind)
    {
        if (StepOf(kind) is not { } step || !step.IsComplete)
            throw new InvalidOperationException("privacy.steps_incomplete");
    }

    private void RequireOpenDeletion(string actor)
    {
        if (string.IsNullOrWhiteSpace(actor))
            throw new InvalidOperationException("privacy.resolver_required");

        if (RequestType != PrivacyRequestType.AccountDeletion)
            throw new InvalidOperationException("privacy.steps_only_for_deletion");

        if (Status is not PrivacyRequestStatus.Requested)
            throw new InvalidOperationException("privacy.request_already_resolved");
    }

    /// <summary>
    /// The operator did the work the request asks for, and says so.
    /// </summary>
    /// <remarks>
    /// A <see cref="PrivacyRequestType.DataExport"/> completion must carry where the export actually
    /// landed — without this, «Виконано» recorded only that an operator clicked a button, never that a
    /// file reached anyone (#4533: the public copy promised a self-service export while
    /// <c>Complete()</c> could be called with nothing produced). <paramref name="resolvedBy"/> and the
    /// already-resolved guard are checked here, ahead of <see cref="Resolve"/>, so a missing artefact is
    /// refused before the aggregate's state is touched — not after.
    /// </remarks>
    public void Complete(string resolvedBy, string? note, DateTimeOffset now, string? artifactReference = null)
    {
        if (string.IsNullOrWhiteSpace(resolvedBy))
            throw new InvalidOperationException("privacy.resolver_required");

        if (Status is not PrivacyRequestStatus.Requested)
            throw new InvalidOperationException("privacy.request_already_resolved");

        if (RequestType == PrivacyRequestType.DataExport && string.IsNullOrWhiteSpace(artifactReference))
            throw new InvalidOperationException("privacy.export_artifact_required");

        // DEC-303: a deletion is completed only by executing it, after every step (ExecuteDeletion records the execution first).
        if (RequestType == PrivacyRequestType.AccountDeletion && StepOf(PrivacyRequestStepKind.Executed) is null)
            throw new InvalidOperationException("privacy.steps_incomplete");

        Resolve(PrivacyRequestStatus.Completed, resolvedBy, note, now);
        ArtifactReference = RequestType == PrivacyRequestType.DataExport ? artifactReference!.Trim() : null;
        _domainEvents.Add(new PrivacyRequestCompleted(ActorId, Id, RequestType, resolvedBy, now));
    }

    /// <summary>
    /// The operator refuses the request — and must say why.
    /// </summary>
    /// <remarks>
    /// The reason is required where <see cref="Complete"/>'s note is optional, and that asymmetry is the
    /// point: GDPR lets a controller refuse, but a refusal the person cannot be told the grounds for is
    /// indistinguishable from silently dropping the request, which is the failure this whole slice exists
    /// to end. Completing needs no words because the effect speaks — the data is gone.
    /// </remarks>
    public void Reject(string resolvedBy, string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("privacy.rejection_reason_required");

        Resolve(PrivacyRequestStatus.Rejected, resolvedBy, reason, now);
        _domainEvents.Add(new PrivacyRequestRejected(ActorId, Id, RequestType, resolvedBy, reason, now));
    }

    private void Resolve(PrivacyRequestStatus terminal, string resolvedBy, string? note, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(resolvedBy))
            throw new InvalidOperationException("privacy.resolver_required");

        // Terminal means terminal. Re-resolving would rewrite ResolvedBy and ResolvedAtUtc, destroying
        // the record of who discharged the obligation and when — the one fact this state exists to keep.
        if (Status is not PrivacyRequestStatus.Requested)
            throw new InvalidOperationException("privacy.request_already_resolved");

        Status = terminal;
        ResolvedBy = resolvedBy;
        ResolutionNote = string.IsNullOrWhiteSpace(note) ? null : note;
        ResolvedAtUtc = now;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
