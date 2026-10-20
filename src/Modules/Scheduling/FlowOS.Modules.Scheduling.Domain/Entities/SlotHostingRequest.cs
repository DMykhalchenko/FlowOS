// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

// DEC-249 D21-K1/O3 — a teacher wants to run a class in a FOREIGN studio. That is a request the studio confirms,
// not a slot minted at the create door: every ScheduleSlot mint refuses a HostStudio organiser with
// `schedule.hosting_request_required`, and the confirmation of THIS aggregate is the one producer of such a slot
// (ScheduleSlot.CreateHostedClass). Until Confirmed the class is only the teacher's draft-request; it enters the
// studio's schedule only when the studio confirms.
//
// ITenantOwned on the TARGET (confirming) studio — the exact shape of Leasing's HallRentalRequest: the decision
// is the studio's, and the requester is a platform actor from outside the tenant that travels as a
// PlatformActorId, never a foreign key. It is therefore an ordinary tenant-owned aggregate (no scope marker is
// absent, so PlatformScopeRatificationGuardTests does not apply; TenantOwnershipCoverageTests covers it). No
// overlap with HallRentalRequest, which is a paid rental of a hall.
//
// The proposed-class spec is held inline (flat fields, like ScheduleSlot's own) rather than as a nested VO, so EF
// binds it without the constructor-complex-type hazard (#7423). The HALL is deliberately NOT here: the confirming
// studio assigns one of its own halls at Confirm (owner decision 2026-10-20), so a teacher never names a foreign
// studio's hall.
public sealed class SlotHostingRequest : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public SlotHostingRequestId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PlatformActorId RequesterActorId { get; private set; }

    public SlotHostingStatus Status { get; private set; }

    // The class the teacher designed in the wizard, held until Confirm mints the real slot.
    public string Title { get; private set; } = string.Empty;
    public TimeRange ProposedRange { get; private set; }
    public int Capacity { get; private set; }
    public string Discipline { get; private set; } = string.Empty;
    public long? PriceKopecks { get; private set; }
    public string? Description { get; private set; }
    public string? CoverImageUrl { get; private set; }
    public ScheduleEventType EventType { get; private set; }
    public ClassFormat Format { get; private set; }
    // The raw meeting link for an online class; resolved into a MeetingLink only when the slot is minted. Null for
    // an in-person class.
    public string? MeetingLink { get; private set; }
    public bool ByInvitation { get; private set; }
    public PaymentTerms PaymentTerms { get; private set; } = PaymentTerms.Default;

    // The studio has until the class start to decide (owner decision 2026-10-20); a sweeper expires a request left
    // Pending past this (DEC-255 D21-K11). Equal to ProposedRange.StartUtc, kept as its own column so the sweeper
    // query and the ActionItem deadline read one field.
    public DateTimeOffset ResponseDeadlineUtc { get; private set; }

    // The slot the confirmation created; null until then (mirrors HallRentalRequest.HostLeaseId).
    public ScheduleSlotId? PublishedSlotId { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public HostingParty? CancelledBy { get; private set; }
    public string? ReasonCode { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private SlotHostingRequest() { }

    // The teacher sends the request. The proposed class is validated here with the same field rules
    // ScheduleSlot.CreateCore applies, so a spec that could never be confirmed is refused at the door rather than
    // left Pending for a studio to discover. The HALL is not a parameter — the studio assigns it at Confirm.
    public static SlotHostingRequest Request(
        TenantId studioTenant,
        PlatformActorId requesterActorId,
        string title,
        TimeRange proposedRange,
        int capacity,
        string discipline,
        long? priceKopecks,
        string? description,
        string? coverImageUrl,
        ScheduleEventType eventType,
        ClassFormat format,
        string? meetingLink,
        bool byInvitation,
        PaymentTerms? paymentTerms,
        DateTimeOffset now)
    {
        if (requesterActorId.Value == Guid.Empty)
            throw new InvalidOperationException("slot_hosting.requester_required");

        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("schedule.slot_title_required");

        if (title.Length > 120)
            throw new InvalidOperationException("schedule.slot_title_too_long");

        if (string.IsNullOrWhiteSpace(discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!proposedRange.IsValid())
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        // A class that has already begun cannot be requested: a request that could never be confirmed (Confirm
        // refuses a past start too) is refused here, not left Pending.
        if (proposedRange.StartUtc <= now)
            throw new InvalidOperationException("slot_hosting.window_in_past");

        if (capacity <= 0)
            throw new InvalidOperationException("schedule.capacity_invalid");

        // A hosting request mints a single slot at Confirm (CreateHostedClass passes no RecurrenceGroupId), so a
        // Series spec could never be confirmed (CreateCore's EnsureEventTypeAgreesWithRecurrence refuses it) —
        // refuse it at the door rather than leave it Pending for the studio to discover it cannot confirm.
        if (eventType == ScheduleEventType.Series)
            throw new InvalidOperationException("schedule.event_type_series_requires_recurrence");

        // INV-SCH-007 / the individual-seat rule, mirrored so the request carries a spec Confirm will accept.
        if (byInvitation && eventType != ScheduleEventType.Individual)
            throw new InvalidOperationException("schedule.by_invitation_requires_individual");

        if (eventType == ScheduleEventType.Individual && capacity != 1)
            throw new InvalidOperationException("schedule.individual_capacity_must_be_one");

        if (priceKopecks < 0)
            throw new InvalidOperationException("schedule.price_negative");

        // INV-SCH-008/010 — an online class is defined by its room link; an in-person one names none here (its
        // venue is the studio's hall, assigned at Confirm).
        var normalizedLink = string.IsNullOrWhiteSpace(meetingLink) ? null : meetingLink.Trim();
        if (format == ClassFormat.Online && normalizedLink is null)
            throw new InvalidOperationException("schedule.online_link_required");

        if (format == ClassFormat.InPerson && normalizedLink is not null)
            throw new InvalidOperationException("schedule.meeting_link_requires_online");

        // Validate the link's FORMAT at the door, exactly as CreateCore will when the slot is minted
        // (ResolveMeetingLink → MeetingLink.Create). Without this a non-empty-but-malformed link ("hello")
        // passes Request and then fails Confirm with schedule.meeting_link_invalid — a request stuck Pending
        // until it expires, the very "refused at the door" promise this method makes.
        if (normalizedLink is not null)
            FlowOS.BuildingBlocks.Domain.Online.MeetingLink.Create(normalizedLink);

        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (normalizedDescription is { Length: > 2000 })
            throw new InvalidOperationException("schedule.slot_description_too_long");

        var resolvedTerms = paymentTerms ?? PaymentTerms.Default;
        resolvedTerms.EnsureValid();

        var request = new SlotHostingRequest
        {
            Id = SlotHostingRequestId.New(),
            TenantId = studioTenant,
            RequesterActorId = requesterActorId,
            Status = SlotHostingStatus.Pending,
            Title = title.Trim(),
            ProposedRange = proposedRange,
            Capacity = capacity,
            Discipline = discipline.Trim(),
            PriceKopecks = priceKopecks,
            Description = normalizedDescription,
            CoverImageUrl = string.IsNullOrWhiteSpace(coverImageUrl) ? null : coverImageUrl.Trim(),
            EventType = eventType,
            Format = format,
            MeetingLink = normalizedLink,
            ByInvitation = byInvitation,
            PaymentTerms = resolvedTerms,
            ResponseDeadlineUtc = proposedRange.StartUtc,
            RequestedAt = now,
        };

        request._domainEvents.Add(new SlotHostingRequestSent(
            request.Id, studioTenant, requesterActorId, request.Title, proposedRange.StartUtc, now));

        return request;
    }

    // The studio confirmed. The caller (ConfirmSlotHostingRequestHandler) mints the published slot
    // (ScheduleSlot.CreateHostedClass) in the same unit of work and hands its id here; this records it and raises
    // the fact. A request confirmed after the class started can never become a valid future class, so refuse it —
    // the same question Request asked at the door, asked again at the moment it matters (mirrors HallRentalRequest).
    public void Confirm(ScheduleSlotId publishedSlotId, DateTimeOffset now)
    {
        RequirePending();

        if (ProposedRange.StartUtc <= now)
            throw new InvalidOperationException("slot_hosting.window_in_past");

        Status = SlotHostingStatus.Confirmed;
        PublishedSlotId = publishedSlotId;
        DecidedAt = now;

        _domainEvents.Add(new SlotHostingRequestConfirmed(Id, TenantId, RequesterActorId, publishedSlotId, now));
    }

    public void Decline(string reasonCode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("slot_hosting.reason_code_required");

        RequirePending();

        Status = SlotHostingStatus.Declined;
        DecidedAt = now;
        ReasonCode = reasonCode;

        _domainEvents.Add(new SlotHostingRequestDeclined(Id, TenantId, RequesterActorId, reasonCode, now));
    }

    // Pending-only, either party. After Confirmed the request IS a slot, and cancelling the class is
    // ScheduleSlot.Cancel — there is nothing to cancel here (unlike HallRentalRequest, whose Confirmed lease can
    // still be cancelled).
    public void Cancel(HostingParty by, string reasonCode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("slot_hosting.reason_code_required");

        if (!Enum.IsDefined(by))
            throw new InvalidOperationException("slot_hosting.party_invalid");

        RequirePending();

        Status = SlotHostingStatus.Cancelled;
        CancelledAt = now;
        CancelledBy = by;
        ReasonCode = reasonCode;

        _domainEvents.Add(new SlotHostingRequestCancelled(Id, TenantId, RequesterActorId, by, reasonCode, now));
    }

    // Driven by the expiry sweeper (DEC-255 D21-K11). Idempotent: returns false, raising nothing, when the request
    // is not Pending or the deadline has not passed — the caller sweeps a batch and the CALLER owns redelivery, the
    // same shape ActionItem.Expire uses.
    public bool Expire(DateTimeOffset now)
    {
        if (Status != SlotHostingStatus.Pending || ResponseDeadlineUtc > now)
            return false;

        Status = SlotHostingStatus.Expired;
        DecidedAt = now;

        _domainEvents.Add(new SlotHostingRequestExpired(Id, TenantId, RequesterActorId, now));
        return true;
    }

    private void RequirePending()
    {
        if (Status != SlotHostingStatus.Pending)
            throw new InvalidOperationException("slot_hosting.not_pending");
    }
}
