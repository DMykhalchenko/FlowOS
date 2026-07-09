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

    // DEC-059 — a role expected but not yet checked in (roster pre-population, #2278). Nothing in the
    // current Open()/check-in flow creates one yet; this exists so Seal()'s pending-part guard has
    // something real to guard against and to make ResolvePendingAsNotFulfilled meaningful.
    internal static ParticipantPart CreatePending(
        ParticipantPartId id,
        ActRole role,
        TrustSubjectRef? subject)
        => new()
        {
            Id = id,
            Role = role,
            Subject = subject,
            Fulfilment = PartFulfilment.Pending,
            CommitKind = CommitKind.Booked,
            RecordedBy = default,
        };

    // DEC-059 timeout path — converts THIS part in place (never adds a duplicate part for the role).
    internal void MarkNotFulfilled() => Fulfilment = PartFulfilment.NotFulfilled;

    // #2278 — roster confirm: converts a Pending placeholder to Present in place (never adds a
    // duplicate part for the same role/subject). Subject is re-set because a substitute may check in
    // against a role expected for someone else (e.g. a sub teacher).
    internal void MarkPresent(TrustSubjectRef subject, CommitKind commitKind, TrustSubjectRef recordedBy)
    {
        Subject = subject;
        Fulfilment = PartFulfilment.Present;
        CommitKind = commitKind;
        RecordedBy = recordedBy;
    }
}
