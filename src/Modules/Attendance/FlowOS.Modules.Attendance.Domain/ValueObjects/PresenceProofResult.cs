namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

public abstract record PresenceProofResult
{
    public sealed record Assembled : PresenceProofResult;
    public sealed record NotFulfilled(IReadOnlyList<ActRole> MissingRoles) : PresenceProofResult;
}
