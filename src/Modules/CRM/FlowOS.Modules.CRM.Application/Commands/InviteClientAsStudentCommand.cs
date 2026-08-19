// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

// #2168 — issue the invitation that lets a client become a student.
//
// Re-inviting the same client returns the SAME live invitation rather than minting a second one. Two valid
// tokens for one client is not a richer feature, it is a second key to the same door that nobody can revoke
// by mistake — and a practitioner who taps «Запросити» twice because they lost the first message means
// "give me the link again", not "issue another one".
public sealed record InviteClientAsStudentCommand(TenantId TenantId, ClientId ClientId);

public sealed class InviteClientAsStudentHandler
{
    private readonly IClientRepository _clients;
    private readonly IClientInvitationRepository _invitations;

    public InviteClientAsStudentHandler(IClientRepository clients, IClientInvitationRepository invitations)
    {
        _clients = clients;
        _invitations = invitations;
    }

    public async Task<InvitationToken> HandleAsync(InviteClientAsStudentCommand command, CancellationToken cancellationToken)
    {
        var client = await _clients.FindAsync(command.ClientId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("crm.client_not_found");

        if (client.IsErased)
            throw new InvalidOperationException("crm.client_erased");
        if (client.Status == ClientStatus.Blocked)
            throw new InvalidOperationException("crm.client_blocked");
        if (client.LinkedActorId is not null)
            throw new InvalidOperationException("crm.client_already_linked");

        var now = DateTimeOffset.UtcNow;

        var existing = await _invitations
            .FindPendingForClientAsync(command.TenantId, command.ClientId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null && existing.CanBeAccepted(now))
            return existing.Token;

        var invitation = ClientInvitation.Issue(command.TenantId, command.ClientId, now);
        await _invitations.AddAsync(invitation, cancellationToken).ConfigureAwait(false);
        await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return invitation.Token;
    }
}
