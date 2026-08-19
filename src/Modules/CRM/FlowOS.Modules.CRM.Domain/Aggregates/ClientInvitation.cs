// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Aggregates;

// #2168 — the invitation that turns a name in a studio's client list into a person with an account.
//
// A Client can exist with no account at all: the practitioner wrote them down. Inviting them as a student is
// the one moment those two facts are joined — and it happens across a gap the platform does not own. The
// practitioner sends a link through Telegram, or reads it aloud; the person arrives holding a token and
// nothing else, not even a session. So the token is the credential, and this aggregate is what it unlocks.
//
// Deliberately NOT modelled here: delivery. There is no email sender in this codebase (#1967 — none has ever
// been written), so an invitation that could only be *sent* would be an invitation nobody could receive.
// The invitation exists; how it travels is the practitioner's business, and when a channel sender is built it
// will carry this same token and change nothing below this line.
public sealed class ClientInvitation : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    // Long enough that a person can accept it after a weekend, short enough that a link pasted into a group
    // chat two months ago is no longer a way into a studio's client record.
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    public ClientInvitationId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ClientId ClientId { get; private set; }
    public InvitationToken Token { get; private set; }
    public ClientInvitationStatus Status { get; private set; } = ClientInvitationStatus.Pending;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public PlatformActorId? AcceptedBy { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private ClientInvitation() { }

    public static ClientInvitation Issue(TenantId tenantId, ClientId clientId, DateTimeOffset now)
    {
        var invitation = new ClientInvitation
        {
            Id = ClientInvitationId.New(),
            TenantId = tenantId,
            ClientId = clientId,
            Token = InvitationToken.New(),
            Status = ClientInvitationStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        };

        invitation._events.Add(new ClientInvited(tenantId, clientId, invitation.Id, invitation.ExpiresAt, now));
        return invitation;
    }

    // An invitation is expired the moment the clock says so — nothing had to run for that to be true.
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    // The one question the UI is allowed to ask before offering the link, and the one the endpoint asks
    // before honouring it. Same question, one answer.
    public bool CanBeAccepted(DateTimeOffset now)
        => Status == ClientInvitationStatus.Pending && !IsExpired(now);

    public void Accept(PlatformActorId actorId, DateTimeOffset now)
    {
        // Idempotent for the same person: a double-submitted registration, or a link opened twice in two
        // tabs, must not read as "this invitation was already used by someone else".
        if (Status == ClientInvitationStatus.Accepted && AcceptedBy == actorId)
            return;

        if (Status == ClientInvitationStatus.Accepted)
            throw new InvalidOperationException("crm.invitation_already_accepted");
        if (Status == ClientInvitationStatus.Revoked)
            throw new InvalidOperationException("crm.invitation_revoked");
        if (IsExpired(now))
            throw new InvalidOperationException("crm.invitation_expired");

        Status = ClientInvitationStatus.Accepted;
        AcceptedAt = now;
        AcceptedBy = actorId;

        _events.Add(new ClientInvitationAccepted(TenantId, ClientId, Id, actorId, now));
    }

    public void Revoke(DateTimeOffset now)
    {
        if (Status == ClientInvitationStatus.Revoked)
            return;
        if (Status == ClientInvitationStatus.Accepted)
            throw new InvalidOperationException("crm.invitation_already_accepted");

        Status = ClientInvitationStatus.Revoked;
        _events.Add(new ClientInvitationRevoked(TenantId, ClientId, Id, now));
    }
}
