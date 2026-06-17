using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Entities;

// Entity within ActOccurrence's consistency boundary. Represents one role-holder's signature.
public sealed class ParticipantPart
{
    public ParticipantPartId Id { get; private set; }
    public ActRole Role { get; private set; }
    // Null when the role was recorded as not fulfilled (no subject arrived).
    public TrustSubjectRef? Subject { get; private set; }
    public PartFulfilment Fulfilment { get; private set; }
    public CommitKind CommitKind { get; private set; }
    public TrustSubjectRef RecordedBy { get; private set; }

    // Required by EF Core.
    private ParticipantPart() { }

    internal static ParticipantPart Create(
        ParticipantPartId id,
        ActRole role,
        TrustSubjectRef subject,
        CommitKind commitKind,
        TrustSubjectRef recordedBy)
        => new()
        {
            Id = id,
            Role = role,
            Subject = subject,
            Fulfilment = PartFulfilment.Present,
            CommitKind = commitKind,
            RecordedBy = recordedBy,
        };

    internal static ParticipantPart CreateNotFulfilled(
        ParticipantPartId id,
        ActRole role,
        TrustSubjectRef? subject)
        => new()
        {
            Id = id,
            Role = role,
            Subject = subject,
            Fulfilment = PartFulfilment.NotFulfilled,
            CommitKind = CommitKind.Booked,
            RecordedBy = default,
        };
}
