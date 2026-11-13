// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Access;

// DEC-257 / #7435 — one person's access to one space. A space has one owner and any number of administrators; an administrator can do
// everything except the tariff and the invoices, the payment providers, and deleting the space (those are the owner's, checked on the server).
//
// The Host role (FlowOSRoles.Host) stays what it was: the claim that a person works in a studio, behind every StudioStaff gate. This row is the
// finer fact on top of it — WHICH of the two a Host is — so the 22 existing gates keep working and only the three owner-only areas read it.
public sealed class SpaceMember : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public PlatformActorId ActorId { get; private set; }

    public SpaceRole Role { get; private set; }

    public SpaceMemberStatus Status { get; private set; }

    // Who invited (the owner), null for an owner row — the creator of a space was not invited by anyone.
    public PlatformActorId? InvitedBy { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? JoinedAtUtc { get; private set; }

    private SpaceMember() { }

    public static SpaceMember CreateOwner(TenantId space, PlatformActorId actor, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = space,
        ActorId = actor,
        Role = SpaceRole.Owner,
        Status = SpaceMemberStatus.Active,
        CreatedAtUtc = now,
        JoinedAtUtc = now,
    };

    public static SpaceMember InviteAdministrator(TenantId space, PlatformActorId actor, PlatformActorId invitedBy, DateTimeOffset now)
    {
        if (actor == invitedBy)
            throw new InvalidOperationException("space_member.cannot_invite_self");

        var member = new SpaceMember
        {
            Id = Guid.NewGuid(),
            TenantId = space,
            ActorId = actor,
            Role = SpaceRole.Administrator,
            Status = SpaceMemberStatus.Invited,
            InvitedBy = invitedBy,
            CreatedAtUtc = now,
        };
        member._domainEvents.Add(new SpaceAdministratorInvited(space, member.Id, actor, invitedBy, now));
        return member;
    }

    // Idempotent on an already-active member: accepting twice is one acceptance.
    public void Accept(DateTimeOffset now)
    {
        if (Status == SpaceMemberStatus.Active)
            return;

        Status = SpaceMemberStatus.Active;
        JoinedAtUtc = now;
        _domainEvents.Add(new SpaceInvitationAccepted(TenantId, Id, ActorId, now));
    }

    // The owner takes an invitation back. Only an invitation that is still waiting can be withdrawn: an accepted administrator is removed, which is not an event of the invitation.
    public void Withdraw(DateTimeOffset now)
    {
        if (Status != SpaceMemberStatus.Invited)
            return;

        _domainEvents.Add(new SpaceInvitationWithdrawn(TenantId, Id, ActorId, now));
    }

    // The owner is not removed; handing a space to someone else is a different act (a transfer), not built.
    public void EnsureRemovable()
    {
        if (Role == SpaceRole.Owner)
            throw new InvalidOperationException("space_member.owner_cannot_be_removed");
    }

    /// <summary>An invited person holds nothing yet; only an accepted row opens a gate.</summary>
    public bool GrantsAccess => Status == SpaceMemberStatus.Active;
}
