// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence;

// DEC-397 — the team chats of spaces. Every read filters by the space it is given (the rows are tenant-owned), so there is no way to reach another space's chat from here.
public sealed class EfTeamConversationRepository : ITeamConversationRepository
{
    private const string UniqueViolation = "23505";

    private readonly ConversationsDbContext _db;
    private readonly List<object> _pending = [];

    public EfTeamConversationRepository(ConversationsDbContext db) => _db = db;

    public Task<TeamConversation?> FindBySpaceAsync(TenantId space, CancellationToken cancellationToken)
        => _db.TeamConversations.FirstOrDefaultAsync(c => c.TenantId == space, cancellationToken);

    public Task<TeamConversation?> FindByIdAsync(TeamConversationId id, CancellationToken cancellationToken)
        => _db.TeamConversations.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task AddAsync(TeamConversation conversation, CancellationToken cancellationToken)
    {
        await _db.TeamConversations.AddAsync(conversation, cancellationToken).ConfigureAwait(false);
        _pending.Add(conversation);
    }

    public async Task AddMessageAsync(TeamMessage message, CancellationToken cancellationToken)
    {
        await _db.TeamMessages.AddAsync(message, cancellationToken).ConfigureAwait(false);
        _pending.Add(message);
    }

    public async Task<IReadOnlyList<TeamMessage>> GetMessagesAsync(
        TenantId space, TeamConversationId conversation, MessageCursor? before, int take, CancellationToken cancellationToken)
    {
        IQueryable<TeamMessage> query;
        if (before is { } cursor)
        {
            // Strictly older in the total order (SentAt, Id), as the two-party thread does: the comparison of two uuids is SQL because EF cannot translate it through the id's
            // value conversion. The space is part of the filter, so a conversation id of another space reaches nothing.
            var spaceId = space.Value;
            var conversationId = conversation.Value;
            var sentAt = cursor.SentAt;
            var cursorId = cursor.Id.Value;
            query = _db.TeamMessages.FromSql(
                $"""
                 SELECT * FROM conversations.team_messages
                 WHERE tenant_id = {spaceId} AND conversation_id = {conversationId}
                   AND (sent_at < {sentAt} OR (sent_at = {sentAt} AND id < {cursorId}))
                 """);
        }
        else
        {
            query = _db.TeamMessages.Where(m => m.TenantId == space && m.ConversationId == conversation);
        }

        return await query.AsNoTracking().OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MessageCursor>> SearchMessagesAsync(
        TenantId space, TeamConversationId conversation, string text, int take, CancellationToken cancellationToken)
    {
        // As the two-party search: ILIKE over a literal, the space and the chat are the filter before the text is.
        var spaceId = space.Value;
        var conversationId = conversation.Value;
        var pattern = ChatSearchPattern.Contains(text);
        var hits = await _db.TeamMessages
            .FromSql(
                $"""
                 SELECT * FROM conversations.team_messages
                 WHERE tenant_id = {spaceId} AND conversation_id = {conversationId} AND NOT is_redacted AND text ILIKE {pattern} ESCAPE '\'
                 """)
            .AsNoTracking()
            .OrderByDescending(m => m.SentAt)
            .ThenByDescending(m => m.Id)
            .Take(take)
            .Select(m => new { m.SentAt, m.Id })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. hits.Select(h => new MessageCursor(h.SentAt, h.Id))];
    }

    public Task<int> CountUnreadAsync(
        TenantId space, TeamConversationId conversation, PlatformActorId reader, DateTimeOffset? after, CancellationToken cancellationToken)
        => _db.TeamMessages.AsNoTracking()
            .Where(m => m.TenantId == space && m.ConversationId == conversation && m.Author != reader && (after == null || m.SentAt > after))
            .CountAsync(cancellationToken);

    public Task<DateTimeOffset?> GetLatestOtherReadUpToAsync(TenantId space, TeamConversationId conversation, PlatformActorId reader, CancellationToken cancellationToken)
        => _db.TeamReadMarks.AsNoTracking()
            .Where(r => r.TenantId == space && r.ConversationId == conversation && r.Reader != reader)
            .MaxAsync(r => (DateTimeOffset?)r.ReadUpTo, cancellationToken);

    public Task<TeamReadMark?> FindReadMarkAsync(TenantId space, TeamConversationId conversation, PlatformActorId reader, CancellationToken cancellationToken)
        => _db.TeamReadMarks.FirstOrDefaultAsync(r => r.TenantId == space && r.ConversationId == conversation && r.Reader == reader, cancellationToken);

    public async Task AddReadMarkAsync(TeamReadMark mark, CancellationToken cancellationToken)
    {
        await _db.TeamReadMarks.AddAsync(mark, cancellationToken).ConfigureAwait(false);
        _pending.Add(mark);
    }

    // Deliberately NOT filtered by space (the person's words in every space): call only from ErasePersonCommand and ExportConversationsQuery - the context has no query filter to catch another caller.
    public Task<int> RedactMessagesByAuthorAsync(PlatformActorId author, CancellationToken cancellationToken)
        => _db.TeamMessages
            .Where(m => m.Author == author && !m.IsRedacted)
            .ExecuteUpdateAsync(
                set => set.SetProperty(m => m.Text, string.Empty).SetProperty(m => m.IsRedacted, true).SetProperty(m => m.ContextKind, (string?)null).SetProperty(m => m.ContextId, (Guid?)null),
                cancellationToken);

    public async Task<int> ClearMentionsOfAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        var id = person.Value;
        var made = await _db.Database.ExecuteSqlAsync(
            $"UPDATE conversations.team_messages SET mentioned_actor_ids = '{{}}'::uuid[] WHERE author_id = {id} AND cardinality(mentioned_actor_ids) > 0", cancellationToken).ConfigureAwait(false);
        var received = await _db.Database.ExecuteSqlAsync(
            $"UPDATE conversations.team_messages SET mentioned_actor_ids = array_remove(mentioned_actor_ids, {id}) WHERE {id} = ANY(mentioned_actor_ids)", cancellationToken).ConfigureAwait(false);
        return made + received;
    }

    public Task<int> RemoveReadMarksOfAsync(PlatformActorId reader, CancellationToken cancellationToken)
        => _db.TeamReadMarks.Where(r => r.Reader == reader).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<TeamMessage>> GetMessagesByAuthorAsync(PlatformActorId author, int skip, int take, CancellationToken cancellationToken)
        => await _db.TeamMessages.AsNoTracking().Where(m => m.Author == author).OrderBy(m => m.SentAt).ThenBy(m => m.Id).Skip(skip).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            _pending.Clear();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation } pg && pg.ConstraintName == ConversationsDbContext.TeamSpaceIndexName)
        {
            // The lost first message: what this repository added is discarded, never anything another component of the circuit is still holding.
            foreach (var entity in _pending)
                _db.Entry(entity).State = EntityState.Detached;
            _pending.Clear();

            throw new TeamConversationAlreadyExistsException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation } pg && pg.ConstraintName == ConversationsDbContext.TeamReadMarkKeyName)
        {
            foreach (var entity in _pending)
                _db.Entry(entity).State = EntityState.Detached;
            _pending.Clear();

            throw new TeamReadMarkAlreadyExistsException();
        }
    }
}
