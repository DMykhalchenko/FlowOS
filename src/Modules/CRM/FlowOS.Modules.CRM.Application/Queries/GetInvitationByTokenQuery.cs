// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

// What the invitation LANDING page needs to know, for a visitor who is nobody yet. Carefully not more than
// that: a stranger holding a token learns the first name they were invited under and which studio invited
// them — never the client's email, phone, or the practitioner's private note. The token is a credential to
// JOIN, not a credential to READ a studio's client record.
public sealed record InvitationPreview(
    TenantId TenantId,
    Guid ClientId,
    string FirstName,
    bool CanBeAccepted,
    string Reason,
    DateTimeOffset ExpiresAt);

public sealed class GetInvitationByTokenQuery
{
    private readonly IClientInvitationRepository _invitations;
    private readonly IClientRepository _clients;
    private readonly TimeProvider _clock;

    public GetInvitationByTokenQuery(IClientInvitationRepository invitations, IClientRepository clients, TimeProvider clock)
    {
        _invitations = invitations;
        _clients = clients;
        _clock = clock;
    }

    public async Task<InvitationPreview?> HandleAsync(string token, CancellationToken cancellationToken)
    {
        var invitation = await _invitations
            .FindByTokenAsync(new InvitationToken(token), cancellationToken)
            .ConfigureAwait(false);

        if (invitation is null)
            return null;

        var client = await _clients
            .FindAsync(invitation.ClientId, invitation.TenantId, cancellationToken)
            .ConfigureAwait(false);

        if (client is null || client.IsErased)
            return null;

        var now = _clock.GetUtcNow();

        // Say WHICH way it failed. "This link doesn't work" sends a person to ask the practitioner a question
        // the practitioner also cannot answer.
        var reason = invitation.Status switch
        {
            ClientInvitationStatus.Accepted => "crm.invitation_already_accepted",
            ClientInvitationStatus.Revoked => "crm.invitation_revoked",
            _ when invitation.IsExpired(now) => "crm.invitation_expired",
            _ => string.Empty,
        };

        return new InvitationPreview(
            invitation.TenantId,
            client.Id.Value,
            client.FirstName,
            invitation.CanBeAccepted(now),
            reason,
            invitation.ExpiresAt);
    }
}
