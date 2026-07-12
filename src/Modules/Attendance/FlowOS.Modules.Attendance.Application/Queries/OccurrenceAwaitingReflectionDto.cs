using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// One sealed act still awaiting the caller's reflection, with the edges they may still appraise.
// SlotId is the seam back to Scheduling for the event recap (time·discipline·hall·teacher) the UI draws.
//
// `StudentsPresent` comes from the act's OWN parts, not from Scheduling's booking count (#2598). A
// booking is an intention; a part is what happened. The recap on the reflection page used to draw the
// booking count and so told a student who had just attended that nobody was there — on the one screen
// whose whole purpose is asking them to judge another human honestly.
public sealed record OccurrenceAwaitingReflectionDto(
    Guid OccurrenceId,
    Guid SlotId,
    DateTimeOffset SealedAt,
    int StudentsPresent,
    IReadOnlyList<ReflectionEdgeDto> PendingEdges);

public sealed record ReflectionEdgeDto(Guid Subject, ActRole EdgeKind);
