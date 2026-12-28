// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

/// <summary>
/// DEC-451 (#13667) — one person besides the owner who draws from a shared membership. A child without an account is a client of the
/// space like any other; <see cref="IsChild"/> is what lets the owner see the child's classes and not an adult's.
/// </summary>
public sealed class MembershipMember
{
    public Guid Id { get; private set; }
    public MembershipClientId ClientId { get; private set; }
    public bool IsChild { get; private set; }
    public DateTimeOffset AddedAt { get; private set; }

    // Required by EF Core.
    private MembershipMember() { }

    internal MembershipMember(MembershipClientId clientId, bool isChild, DateTimeOffset addedAt)
    {
        ClientId = clientId;
        IsChild = isChild;
        AddedAt = addedAt;
    }
}
