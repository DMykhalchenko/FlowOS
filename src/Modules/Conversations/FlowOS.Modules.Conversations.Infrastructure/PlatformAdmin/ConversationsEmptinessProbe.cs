// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Conversations.Infrastructure.PlatformAdmin;

/// <summary>
/// Any message the actor wrote whose text is still there, or any conversation the actor is a party of whose side is not erased. A
/// message names a person (<c>Author</c>), so a person with messages must read as having data — and a person whose erasure has run
/// (D24-Q7) must not: their texts are redacted and their threads are marked, so what remains is a reference to an account without a
/// name, kept for the counterpart. A template the person owns is theirs too (DEC-363) and reads as data until their erasure has deleted it.
/// </summary>
public sealed class ConversationsEmptinessProbe : IEmptinessProbe
{
    private readonly ConversationsDbContext _db;

    public ConversationsEmptinessProbe(ConversationsDbContext db) => _db = db;

    public string SourceName => "Conversations.Message";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var person = ConversationParty.Person(actorId);

        var wrote = await _db.Messages.AnyAsync(m => m.Author == actorId && !m.IsRedacted, cancellationToken).ConfigureAwait(false);
        if (wrote)
            return ProbeAnswer.NonZero;

        // The team chats of the spaces (DEC-397): their words there, and the read marks they hold, are theirs as much as a thread's — the same source, one answer.
        if (await _db.TeamMessages.AnyAsync(m => m.Author == actorId && !m.IsRedacted, cancellationToken).ConfigureAwait(false)
            || await _db.TeamReadMarks.AnyAsync(r => r.Reader == actorId, cancellationToken).ConfigureAwait(false))
            return ProbeAnswer.NonZero;

        if (await _db.UserMessageTemplates.AnyAsync(t => t.Owner == person, cancellationToken).ConfigureAwait(false))
            return ProbeAnswer.NonZero;

        // The person's own choice of how the team chats notify them (DEC-397 item 6) is theirs until their erasure has deleted it.
        if (await _db.TeamChatSettings.AnyAsync(s => s.ActorId == actorId, cancellationToken).ConfigureAwait(false))
            return ProbeAnswer.NonZero;

        // The complaints the person sent (#14135) go with their erasure.
        if (await _db.MessageReports.AnyAsync(r => r.ActorId == actorId, cancellationToken).ConfigureAwait(false))
            return ProbeAnswer.NonZero;

        var party = await _db.Conversations
            .AnyAsync(c => (c.PartyA == person && !c.ErasedA) || (c.PartyB == person && !c.ErasedB), cancellationToken)
            .ConfigureAwait(false);
        return party ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
