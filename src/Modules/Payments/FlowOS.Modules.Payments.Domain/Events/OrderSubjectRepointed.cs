using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// The order now stands for a different subject — a rescheduled booking is the case that motivates it
// (#3443). "Repointed" rather than "appended" because that is the effect: the CURRENT subject moves,
// while the previous one stays on the order's list so the trail back is not lost.
public sealed record OrderSubjectRepointed(
    TenantId TenantId, OrderId OrderId, string PreviousSubjectRef, string SubjectRef,
    DateTimeOffset OccurredAt);
