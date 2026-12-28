// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

/// <summary>
/// DEC-451 (#13667) — the link the owner of a shared membership sends to one person: it lets that person join once, for <see cref="ValidDays"/> days. The code is a bearer credential,
/// so it is drawn like a gift's (<see cref="GiftCode"/>, 128 random bits) and is global: the page that opens it looks in every space.
/// </summary>
public sealed class MembershipInvite : ITenantOwned
{
    public const int ValidDays = 7;

    private MembershipInvite() { }

    public MembershipInviteId Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public MembershipId MembershipId { get; private set; }

    public GiftCode Code { get; private set; }

    public PlatformActorId InvitedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public PlatformActorId? AcceptedBy { get; private set; }

    public DateTimeOffset? AcceptedAt { get; private set; }

    public static MembershipInvite Create(TenantId tenantId, MembershipId membershipId, PlatformActorId invitedBy, GiftCode code, DateTimeOffset now) =>
        new()
        {
            Id = MembershipInviteId.New(),
            TenantId = tenantId,
            MembershipId = membershipId,
            InvitedBy = invitedBy,
            Code = code,
            CreatedAt = now,
            ExpiresAt = now.AddDays(ValidDays),
        };

    /// <summary>Whether the link still lets somebody join: not used and not past its date.</summary>
    public bool IsOpen(DateTimeOffset now) => AcceptedAt is null && now <= ExpiresAt;

    public void Accept(PlatformActorId actor, DateTimeOffset now)
    {
        if (!IsOpen(now))
            throw new InvalidOperationException("membership.invite_unavailable");

        AcceptedBy = actor;
        AcceptedAt = now;
    }

    // The account merge (DEC-137 §4): what the retired account did is the surviving account's.
    public void MoveActorOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (InvitedBy == retired)
            InvitedBy = survivor;

        if (AcceptedBy == retired)
            AcceptedBy = survivor;
    }
}
