using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// One sealed act still awaiting the caller's reflection, with the edges they may still appraise.
// SlotId is the seam back to Scheduling for the event recap (time·discipline·hall·teacher) the UI draws.
public sealed record OccurrenceAwaitingReflectionDto(
    Guid OccurrenceId,
    Guid SlotId,
    DateTimeOffset SealedAt,
    IReadOnlyList<ReflectionEdgeDto> PendingEdges);

public sealed record ReflectionEdgeDto(Guid Subject, ActRole EdgeKind);
