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

    /// <summary>
    /// Every party this person acts as: themselves first, then each space they own or administer (#8024). The spaces come from the account
    /// (<see cref="ISpaceAuthority.GetSpacesOfAsync"/>), so the list does not depend on which role the person is acting in; the spaces a caller
    /// names are a hint that adds nothing the authority does not confirm — a named space the person is not in is dropped, never walked.
    /// </summary>
    public async Task<IReadOnlyList<ConversationParty>> ActingPartiesAsync(
        PlatformActorId actor, IReadOnlyCollection<Guid> hintedSpaces, CancellationToken cancellationToken)
    {
        var parties = new List<ConversationParty> { ConversationParty.Person(actor) };
        var seen = new HashSet<Guid>();

        foreach (var space in await _authority.GetSpacesOfAsync(actor, cancellationToken).ConfigureAwait(false))
            if (seen.Add(space.Value))
                parties.Add(ConversationParty.Space(space));

        foreach (var hinted in hintedSpaces.Distinct())
        {
            if (!seen.Add(hinted))
                continue;

            var tenant = new TenantId(hinted);
            if (await _authority.IsOwnerOrAdminAsync(actor, tenant, cancellationToken).ConfigureAwait(false))
                parties.Add(ConversationParty.Space(tenant));
        }

        return parties;
    }
}
