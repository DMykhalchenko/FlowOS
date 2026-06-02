namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

public readonly record struct MembershipId(Guid Value)
{
    public static MembershipId New() => new(Guid.NewGuid());
}
