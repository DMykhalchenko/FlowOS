// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Domain.Zoom;

// DEC-410 item 2: Zoom takes no client-chosen meeting id, so «one meeting per request» is OUR record, keyed
// (person, PendingSlotId) and written BEFORE the call. A retry with the same key reads the outcome here and
// never calls Zoom again; an unknown outcome is recovered by looking for AgendaToken in the person's upcoming
// meetings (item 3). Platform-scoped like the connection it belongs to.
public sealed class ZoomMeetingRequest : IPlatformOwned
{
    // The agenda starts with this prefix; Zoom's list cuts agenda to 250 characters, so it must come first.
    public const string AgendaPrefix = "FlowOS ";

    public ZoomMeetingRequestId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }

    // Chosen by the create page before the class exists; the same value on every retry of one «Створити».
    public Guid PendingSlotId { get; private set; }

    // 12 hex characters, unique per request.
    public string Token { get; private set; } = string.Empty;

    public ZoomMeetingRequestStatus Status { get; private set; }

    public long? MeetingId { get; private set; }
    public string? JoinUrl { get; private set; }

    // A short machine code of a refusal; never Zoom's free text, which may echo personal data.
    public string? FailureCode { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public string AgendaToken => AgendaPrefix + Token;

    // Required by EF Core for materialization.
    private ZoomMeetingRequest() { }

    private ZoomMeetingRequest(ZoomMeetingRequestId id, PlatformActorId actorId, Guid pendingSlotId, string token, DateTimeOffset now)
    {
        Id = id;
        ActorId = actorId;
        PendingSlotId = pendingSlotId;
        Token = token;
        Status = ZoomMeetingRequestStatus.Requested;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static ZoomMeetingRequest Begin(PlatformActorId actorId, Guid pendingSlotId, DateTimeOffset now)
    {
        if (pendingSlotId == Guid.Empty)
            throw new InvalidOperationException("zoom.request.slot_required");

        return new ZoomMeetingRequest(ZoomMeetingRequestId.New(), actorId, pendingSlotId, Guid.NewGuid().ToString("N")[..12], now);
    }

    public void MarkCreated(long meetingId, string joinUrl, DateTimeOffset now)
    {
        if (Status is ZoomMeetingRequestStatus.Created or ZoomMeetingRequestStatus.Deleted)
            throw new InvalidOperationException("zoom.request.already_resolved");
        if (meetingId <= 0 || string.IsNullOrWhiteSpace(joinUrl))
            throw new InvalidOperationException("zoom.request.meeting_required");

        MeetingId = meetingId;
        JoinUrl = joinUrl;
        FailureCode = null;
        Status = ZoomMeetingRequestStatus.Created;
        UpdatedAt = now;
    }

    public void MarkUnknown(DateTimeOffset now)
    {
        if (Status is not (ZoomMeetingRequestStatus.Requested or ZoomMeetingRequestStatus.Unknown))
            throw new InvalidOperationException("zoom.request.already_resolved");

        Status = ZoomMeetingRequestStatus.Unknown;
        UpdatedAt = now;
    }

    public void MarkFailed(string failureCode, DateTimeOffset now)
    {
        if (Status is ZoomMeetingRequestStatus.Created or ZoomMeetingRequestStatus.Deleted)
            throw new InvalidOperationException("zoom.request.already_resolved");
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        FailureCode = failureCode;
        Status = ZoomMeetingRequestStatus.Failed;
        UpdatedAt = now;
    }

    // A refused request may be tried again by the person pressing «Створити» once more: same row, same token.
    public void Retry(DateTimeOffset now)
    {
        if (Status != ZoomMeetingRequestStatus.Failed)
            throw new InvalidOperationException("zoom.request.not_failed");

        FailureCode = null;
        Status = ZoomMeetingRequestStatus.Requested;
        UpdatedAt = now;
    }

    public void MarkDeleted(DateTimeOffset now)
    {
        if (Status != ZoomMeetingRequestStatus.Created)
            throw new InvalidOperationException("zoom.request.not_created");

        Status = ZoomMeetingRequestStatus.Deleted;
        UpdatedAt = now;
    }
}
