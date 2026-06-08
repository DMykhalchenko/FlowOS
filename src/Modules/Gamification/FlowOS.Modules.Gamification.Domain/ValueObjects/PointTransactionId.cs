namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

public readonly record struct PointTransactionId(Guid Value)
{
    public static PointTransactionId New() => new(Guid.NewGuid());
}
