// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// DEC-406 (#10259), docs/architecture/google-meet-links.md §3 — the instructor's wish that a Google Meet link be created for one class
// and put on it. One row per class (session), made when the wizard saves a class with «Google Meet» chosen; the Web worker takes it from
// there: find the class's calendar event, ask Google for the Meet link on it, write the link to the class through Scheduling's own command.
//
// It stores NO link: the link is a DEC-163 secret of the class (Scheduling holds it and reveals it to participants only); this record only
// says whether the wish was fulfilled. Not an aggregate root and raises no events. Tenant-nullable like PractitionerCalendarSyncRecord
// (DEC-109): a class with no studio has no tenant; the key below is NULLS NOT DISTINCT for the same reason.
public sealed class MeetLinkRequest : INullableTenantOwned
{
    // After this many tries the wish is Failed and the host is offered «Спробувати ще раз» / «Вставити своє». Google creates the conference
    // synchronously for a connected calendar (measured 2026-11-14), so the tries are mostly waiting for the class's own calendar event.
    public const int MaxAttempts = 12;

    public Guid Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public Guid SessionId { get; private set; }
    public PlatformActorId PractitionerActorId { get; private set; }
    public MeetLinkRequestState State { get; private set; }
    public string? LastError { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private MeetLinkRequest() { } // for EF Core materialisation

    private MeetLinkRequest(Guid id, TenantId? tenantId, Guid sessionId, PlatformActorId practitionerActorId, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        SessionId = sessionId;
        PractitionerActorId = practitionerActorId;
        State = MeetLinkRequestState.Pending;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static MeetLinkRequest Create(TenantId? tenantId, Guid sessionId, PlatformActorId practitionerActorId, DateTimeOffset now)
    {
        if (sessionId == Guid.Empty)
            throw new InvalidOperationException("meet_link_request.session_required");

        return new MeetLinkRequest(Guid.NewGuid(), tenantId, sessionId, practitionerActorId, now);
    }

    // One attempt did not finish (no event yet, Google not ready, a transient refusal): counted, and after MaxAttempts the wish is Failed.
    public void RecordAttempt(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsurePending();

        AttemptCount++;
        LastError = reason;
        UpdatedAt = now;
        if (AttemptCount >= MaxAttempts)
            State = MeetLinkRequestState.Failed;
    }

    // A refusal a retry cannot clear (no Google connection, Google said 403): Failed at once, with the reason kept.
    public void Fail(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EnsurePending();

        State = MeetLinkRequestState.Failed;
        LastError = reason;
        AttemptCount++;
        UpdatedAt = now;
    }

    // The link is on the class. Terminal.
    public void MarkReady(DateTimeOffset now)
    {
        EnsurePending();

        State = MeetLinkRequestState.Ready;
        LastError = null;
        UpdatedAt = now;
    }

    // «Спробувати ще раз»: only a Failed wish starts again, from zero.
    public void Retry(DateTimeOffset now)
    {
        if (State != MeetLinkRequestState.Failed)
            throw new InvalidOperationException("meet_link_request.not_failed");

        State = MeetLinkRequestState.Pending;
        AttemptCount = 0;
        LastError = null;
        UpdatedAt = now;
    }

    private void EnsurePending()
    {
        if (State != MeetLinkRequestState.Pending)
            throw new InvalidOperationException("meet_link_request.not_pending");
    }
}
