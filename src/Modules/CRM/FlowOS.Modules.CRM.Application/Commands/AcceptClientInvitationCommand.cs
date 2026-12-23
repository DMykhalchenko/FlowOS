// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;

namespace FlowOS.Modules.CRM.Application.Commands;

// #2168 — the handshake. A person who now has an account presents the token, and the studio's Client record
// stops being a name on a list and becomes them.
//
// Both halves happen or neither does: the invitation is spent and the client is linked in one SaveChanges,
// because a spent invitation with an unlinked client is an invitation that can never be used again for a
// client who was never joined — the worst of both.
// Phone (#5503): the actor's own confirmed platform number, resolved by the CALLER — same rule as
// ResolveOrCreateLinkedClientCommand.Phone. Client.Link backfills it onto the Client only when the
// record has none of its own.
public sealed record AcceptClientInvitationCommand(string Token, PlatformActorId ActorId, string? Phone = null);

public sealed record AcceptedInvitation(TenantId TenantId, Guid ClientId);

public sealed class AcceptClientInvitationHandler
{
    private readonly IClientRepository _clients;
    private readonly IClientInvitationRepository _invitations;
    private readonly TimeProvider _clock;

    public AcceptClientInvitationHandler(IClientRepository clients, IClientInvitationRepository invitations, TimeProvider clock)
    {
        _clients = clients;
        _invitations = invitations;
        _clock = clock;
    }

    public async Task<AcceptedInvitation> HandleAsync(AcceptClientInvitationCommand command, CancellationToken cancellationToken)
    {
        var invitation = await _invitations
            .FindByTokenAsync(new Domain.ValueObjects.InvitationToken(command.Token), cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("crm.invitation_not_found");

        var client = await _clients
            .FindAsync(invitation.ClientId, invitation.TenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("crm.client_not_found");

        // Order matters: the invitation's guards are the stricter ones (expired / already spent / revoked),
        // and a Client.Link that succeeded against an invitation that then threw would leave the person
        // joined to a studio that never invited them.
        invitation.Accept(command.ActorId, _clock.GetUtcNow());
        client.Link(command.ActorId, command.Phone);

        await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new AcceptedInvitation(invitation.TenantId, client.Id.Value);
    }
}
