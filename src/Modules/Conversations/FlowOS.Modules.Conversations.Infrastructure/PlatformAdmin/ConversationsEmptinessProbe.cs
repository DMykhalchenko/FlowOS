// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Conversations.Infrastructure.PlatformAdmin;

/// <summary>
/// Any message the actor wrote, or any conversation the actor is a party of. A message names a person (<c>Author</c>), so a
/// person with messages must read as having data — the same answer the account-deletion path asks of every module.
/// </summary>
public sealed class ConversationsEmptinessProbe : IEmptinessProbe
{
    private readonly ConversationsDbContext _db;

    public ConversationsEmptinessProbe(ConversationsDbContext db) => _db = db;

    public string SourceName => "Conversations.Message";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var person = ConversationParty.Person(actorId);

        var wrote = await _db.Messages.AnyAsync(m => m.Author == actorId, cancellationToken).ConfigureAwait(false);
        if (wrote)
            return ProbeAnswer.NonZero;

        var party = await _db.Conversations
            .AnyAsync(c => c.PartyA == person || c.PartyB == person, cancellationToken)
            .ConfigureAwait(false);
        return party ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
