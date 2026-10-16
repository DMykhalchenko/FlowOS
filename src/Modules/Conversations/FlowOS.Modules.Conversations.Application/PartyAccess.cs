// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application;

/// <summary>
/// May this person act as this party — write for it, read for it, mark it read. A person acts only as themselves; a space is
/// acted for by its owner or an administrator (DEC-257, D24-I4). Checked FIRST by every handler: before any conversation is
/// looked up, so a stranger learns nothing about whether it exists.
/// </summary>
public sealed class PartyAccess
{
    private readonly ISpaceAuthority _authority;

    public PartyAccess(ISpaceAuthority authority) => _authority = authority;

    public async Task EnsureMayActAsAsync(PlatformActorId actor, ConversationParty party, CancellationToken cancellationToken)
    {
        if (party.IsPerson)
        {
            if (party.Id != actor.Value)
                throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);
            return;
        }

        var allowed = await _authority
            .IsOwnerOrAdminAsync(actor, new TenantId(party.Id), cancellationToken)
            .ConfigureAwait(false);
        if (!allowed)
            throw new InvalidOperationException(DomainErrorCodes.Conversations.AuthorNotAuthorisedForSpace);
    }
}
