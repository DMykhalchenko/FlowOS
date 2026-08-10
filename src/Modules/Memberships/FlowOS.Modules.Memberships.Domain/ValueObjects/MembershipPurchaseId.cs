namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

public readonly record struct MembershipPurchaseId(Guid Value)
{
    public static MembershipPurchaseId New() => new(Guid.NewGuid());
}
