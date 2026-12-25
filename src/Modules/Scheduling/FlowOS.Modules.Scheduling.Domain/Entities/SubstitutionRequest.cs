// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

// DEC-255 D21-S3/S4/K11 — a host asks a TEACHER (an instructor linked to a platform actor) to take over a class or the rest of a series. The class changes
// leader only when she Accepts; an INSTRUCTOR without an account is assigned at once (ScheduleSlot.ReplaceLeader) and has no request. Same lifecycle shape as
// SlotHostingRequest, in the studio's tenant. The aggregate decides the request; the leader change itself is the caller's ScheduleSlot.ReplaceLeader in the
// same unit of work (the handler calls it right after Accept), so a Pending request changes nothing about the class.
public sealed class SubstitutionRequest : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public SubstitutionRequestId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    // The class asked about; for a series, the first future occurrence at the time of asking (the group is RecurrenceGroupId).
    public ScheduleSlotId SlotId { get; private set; }
    public SubstitutionScope Scope { get; private set; }
    public Guid? RecurrenceGroupId { get; private set; }
    public StudioInstructorId NewLeaderId { get; private set; }
    public PlatformActorId RequestedActorId { get; private set; }
    public PlatformActorId RequestedByActorId { get; private set; }
    public SubstitutionStatus Status { get; private set; }
    public DateTimeOffset ResponseDeadlineUtc { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private SubstitutionRequest() { }

    // `classStartUtc` is the (first affected) occurrence's start: the deadline may not pass it, because a request left open past the start could never be honoured
    // (D21-K9: until the class starts). The host may give a shorter response time.
    public static SubstitutionRequest Request(
        TenantId tenantId,
        ScheduleSlotId slotId,
        SubstitutionScope scope,
        Guid? recurrenceGroupId,
        StudioInstructorId newLeaderId,
        PlatformActorId requestedActorId,
        PlatformActorId requestedByActorId,
        DateTimeOffset classStartUtc,
        DateTimeOffset? responseDeadlineUtc,
        DateTimeOffset now)
    {
        if (requestedActorId.Value == Guid.Empty)
            throw new InvalidOperationException("substitution.requested_actor_required");

        if (requestedByActorId.Value == Guid.Empty)
            throw new InvalidOperationException("substitution.requester_required");

        if (requestedActorId == requestedByActorId)
            throw new InvalidOperationException("substitution.cannot_ask_yourself");

        if (!Enum.IsDefined(scope))
            throw new InvalidOperationException("substitution.scope_invalid");

        if (scope == SubstitutionScope.WholeSeries && recurrenceGroupId is null)
            throw new InvalidOperationException("substitution.series_requires_group");

        if (scope == SubstitutionScope.ThisClass && recurrenceGroupId is not null)
            throw new InvalidOperationException("substitution.group_requires_series_scope");

        if (classStartUtc <= now)
            throw new InvalidOperationException("substitution.class_already_started");

        var deadline = responseDeadlineUtc ?? classStartUtc;
        if (deadline <= now)
            throw new InvalidOperationException("substitution.deadline_in_past");

        if (deadline > classStartUtc)
            throw new InvalidOperationException("substitution.deadline_after_class_start");

        var request = new SubstitutionRequest
        {
            Id = SubstitutionRequestId.New(),
            TenantId = tenantId,
            SlotId = slotId,
            Scope = scope,
            RecurrenceGroupId = recurrenceGroupId,
            NewLeaderId = newLeaderId,
            RequestedActorId = requestedActorId,
            RequestedByActorId = requestedByActorId,
            Status = SubstitutionStatus.Pending,
            ResponseDeadlineUtc = deadline,
            RequestedAt = now,
        };

        request._domainEvents.Add(new SubstitutionRequested(
            request.Id, tenantId, slotId, scope, requestedActorId, requestedByActorId, deadline, now));

        return request;
    }

    // Only the asked teacher decides. A late answer is refused rather than honoured: the sweeper may not have run yet, and a class changed after the deadline
    // is a change nobody agreed to be told about in time.
    public void Accept(PlatformActorId actor, DateTimeOffset now)
    {
        RequireAskedAndOpen(actor, now);

        Status = SubstitutionStatus.Accepted;
        DecidedAt = now;

        _domainEvents.Add(new SubstitutionAccepted(Id, TenantId, SlotId, RequestedActorId, RequestedByActorId, now));
    }

    public void Decline(PlatformActorId actor, DateTimeOffset now)
    {
        RequireAskedAndOpen(actor, now);

        Status = SubstitutionStatus.Declined;
        DecidedAt = now;

        _domainEvents.Add(new SubstitutionDeclined(Id, TenantId, SlotId, RequestedActorId, RequestedByActorId, now));
    }

    // The host withdraws a Pending request (to ask another teacher). Not the asked teacher's call.
    public void Cancel(PlatformActorId actor, DateTimeOffset now)
    {
        if (actor != RequestedByActorId)
            throw new InvalidOperationException("substitution.not_the_requester");

        RequirePending();

        Status = SubstitutionStatus.Cancelled;
        DecidedAt = now;

        _domainEvents.Add(new SubstitutionCancelled(Id, TenantId, SlotId, RequestedActorId, now));
    }

    // #13506 — the class asked about was cancelled, so there is nothing left to answer: nobody's decision, hence no actor. Idempotent like Expire. The same event as
    // a withdrawal by the host, which is what closes the asked teacher's item.
    public bool CloseForCancelledClass(DateTimeOffset now)
    {
        if (Status != SubstitutionStatus.Pending)
            return false;

        Status = SubstitutionStatus.Cancelled;
        DecidedAt = now;

        _domainEvents.Add(new SubstitutionCancelled(Id, TenantId, SlotId, RequestedActorId, now));
        return true;
    }

    // Driven by the expiry sweeper (D21-K11). Idempotent: false, raising nothing, when the request is not Pending or its deadline has not passed.
    public bool Expire(DateTimeOffset now)
    {
        if (Status != SubstitutionStatus.Pending || ResponseDeadlineUtc > now)
            return false;

        Status = SubstitutionStatus.Expired;
        DecidedAt = now;

        _domainEvents.Add(new SubstitutionExpired(Id, TenantId, SlotId, RequestedActorId, RequestedByActorId, now));
        return true;
    }

    private void RequireAskedAndOpen(PlatformActorId actor, DateTimeOffset now)
    {
        if (actor != RequestedActorId)
            throw new InvalidOperationException("substitution.not_the_asked_teacher");

        RequirePending();

        if (ResponseDeadlineUtc <= now)
            throw new InvalidOperationException("substitution.deadline_passed");
    }

    private void RequirePending()
    {
        if (Status != SubstitutionStatus.Pending)
            throw new InvalidOperationException("substitution.not_pending");
    }
}
