// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence;

/// <summary>
/// The store of conversations and messages. **Every read takes the party the caller acts as** — there is no «find by id alone»
/// (INV-PRIV-003) — and a conversation that party is not in simply is not found.
/// </summary>
public sealed class EfConversationRepository : IConversationRepository
{
    private const string UniqueViolation = "23505";

    private readonly ConversationsDbContext _db;
    private readonly List<object> _pending = [];

    public EfConversationRepository(ConversationsDbContext db) => _db = db;

    public Task<Conversation?> FindByPairAsync(ConversationParty one, ConversationParty other, CancellationToken cancellationToken)
    {
        // The pair is stored in the canonical order, whichever side the caller names first.
        var (a, b) = one.CompareTo(other) <= 0 ? (one, other) : (other, one);
        return _db.Conversations.FirstOrDefaultAsync(
            c => c.PartyA == a && c.PartyB == b,
            cancellationToken);
    }

    public Task<Conversation?> FindForParticipantAsync(ConversationId id, ConversationParty participant, CancellationToken cancellationToken) =>
        _db.Conversations.FirstOrDefaultAsync(
            c => c.Id == id && (c.PartyA == participant || c.PartyB == participant),
            cancellationToken);

    public async Task<IReadOnlyList<Conversation>> ListForParticipantAsync(
        ConversationParty participant, int skip, int take, CancellationToken cancellationToken) =>
        await _db.Conversations
            .Where(c => c.PartyA == participant || c.PartyB == participant)
            .OrderByDescending(c => c.LastMessageAt ?? c.StartedAt)
            .ThenByDescending(c => c.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Conversation>> ListSupportAsync(int take, CancellationToken cancellationToken)
    {
        // The platform is always party B in the canonical order (ConversationParty.CompareTo), so one column answers «a support thread».
        var platform = ConversationParty.Platform;
        return await _db.Conversations
            .Where(c => c.PartyB == platform)
            .Where(c => _db.Messages.Any(m => m.ConversationId == c.Id && m.Kind == MessageKind.Regular))
            .OrderByDescending(c => c.LastMessageAt ?? c.StartedAt)
            .ThenByDescending(c => c.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<Conversation?> FindSupportAsync(ConversationId id, CancellationToken cancellationToken)
    {
        var platform = ConversationParty.Platform;
        return _db.Conversations.FirstOrDefaultAsync(c => c.Id == id && c.PartyB == platform, cancellationToken);
    }

    public async Task<IReadOnlySet<ConversationId>> GetPlatformWrittenAsync(
        IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken)
    {
        if (conversations.Count == 0)
            return new HashSet<ConversationId>();

        var platform = ConversationParty.Platform;
        var ids = conversations.ToList();
        var written = await _db.Messages
            .Where(m => ids.Contains(m.ConversationId) && m.OnBehalfOf == platform && m.Kind == MessageKind.Regular)
            .Select(m => m.ConversationId)
            .Distinct()
            // order-free: a set of ids, tested for membership and never shown as a list
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return written.ToHashSet();
    }

    public async Task<IReadOnlyList<Message>> GetMessagesAsync(
        ConversationId id, MessageCursor? before, int take, CancellationToken cancellationToken)
    {
        IQueryable<Message> query;
        if (before is { } cursor)
        {
            // Strictly older in the total order (SentAt, Id): a boundary inside one instant loses no message. The comparison of
            // two uuids is written in SQL because EF cannot translate it through the id's value conversion; the ordering and the
            // page size are composed on top of it as ordinary LINQ.
            var conversation = id.Value;
            var sentAt = cursor.SentAt;
            var cursorId = cursor.Id.Value;
            query = _db.Messages.FromSql(
                $"""
                 SELECT * FROM conversations.messages
                 WHERE conversation_id = {conversation}
                   AND (sent_at < {sentAt} OR (sent_at = {sentAt} AND id < {cursorId}))
                 """);
        }
        else
        {
            query = _db.Messages.Where(m => m.ConversationId == id);
        }

        return await query
            .OrderByDescending(m => m.SentAt)
            .ThenByDescending(m => m.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MessageCursor>> SearchMessagesAsync(ConversationId id, string text, int take, CancellationToken cancellationToken)
    {
        // ILIKE with the person's text as a literal (see ChatSearchPattern): case-insensitive for every alphabet the database collation knows, and the conversation id is the filter before the text is.
        var conversation = id.Value;
        var pattern = ChatSearchPattern.Contains(text);
        var hits = await _db.Messages
            .FromSql(
                $"""
                 SELECT * FROM conversations.messages
                 WHERE conversation_id = {conversation} AND NOT is_redacted AND text ILIKE {pattern} ESCAPE '\'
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

    public Task<IReadOnlyDictionary<ConversationId, Message>> GetLastMessagesAsync(
        IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
        LastMessagesAsync(conversations, exchangedOnly: false, cancellationToken);

    public Task<IReadOnlyDictionary<ConversationId, Message>> GetLastExchangedMessagesAsync(
        IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
        LastMessagesAsync(conversations, exchangedOnly: true, cancellationToken);

    private async Task<IReadOnlyDictionary<ConversationId, Message>> LastMessagesAsync(
        IReadOnlyCollection<ConversationId> conversations, bool exchangedOnly, CancellationToken cancellationToken)
    {
        if (conversations.Count == 0)
            return new Dictionary<ConversationId, Message>();

        // One row per conversation, the newest by (sent_at, id) — the order of ix_messages_conversation_page — so a list of fifty
        // costs one query and not fifty. DISTINCT ON is PostgreSQL's own shape for «the first row of each group».
        var ids = conversations.Select(c => c.Value).ToArray();
        // The kind is stored by name (ConversationsDbContext); a welcome is no exchange (D52-X60).
        var regular = nameof(MessageKind.Regular);
        var rows = await _db.Messages
            .FromSql(
                $"""
                 SELECT DISTINCT ON (conversation_id) *
                 FROM conversations.messages
                 WHERE conversation_id = ANY({ids})
                   AND (NOT {exchangedOnly} OR kind = {regular})
                 ORDER BY conversation_id, sent_at DESC, id DESC
                 """)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(m => m.ConversationId);
    }

    public async Task<IReadOnlyDictionary<ConversationId, int>> CountUnreadAsync(
        ConversationParty reader,
        IReadOnlyCollection<ConversationId> conversations,
        CancellationToken cancellationToken)
    {
        if (conversations.Count == 0)
            return new Dictionary<ConversationId, int>();

        // One query for the whole list: a message is unread for the reader when it is after the reader's mark and the reader did
        // not write it. The mark is the reader's side of the pair — A's or B's, whichever the reader is.
        var ids = conversations.ToList();
        var rows = await (
                from m in _db.Messages
                join c in _db.Conversations on m.ConversationId equals c.Id
                where ids.Contains(c.Id)
                let readerIsA = c.PartyA == reader
                let mark = readerIsA ? c.ReadUpToA : c.ReadUpToB
                where m.OnBehalfOf != reader && (mark == null || m.SentAt > mark)
                group m by c.Id into g
                select new { ConversationId = g.Key, Unread = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.ConversationId, r => r.Unread);
    }

    public Task<int> RedactMessagesOnBehalfOfAsync(ConversationParty party, CancellationToken cancellationToken) =>
        _db.Messages
            .Where(m => m.OnBehalfOf == party && !m.IsRedacted)
            .ExecuteUpdateAsync(
                set => set.SetProperty(m => m.Text, string.Empty).SetProperty(m => m.IsRedacted, true),
                cancellationToken);

    public async Task<IReadOnlyList<Message>> GetMessagesByAuthorAsync(
        PlatformActorId author, int skip, int take, CancellationToken cancellationToken) =>
        await _db.Messages
            .AsNoTracking()
            .Where(m => m.Author == author)
            .OrderBy(m => m.SentAt)
            .ThenBy(m => m.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(Conversation conversation, CancellationToken cancellationToken)
    {
        _db.Conversations.Add(conversation);
        _pending.Add(conversation);
        return Task.CompletedTask;
    }

    public Task AddMessageAsync(Message message, CancellationToken cancellationToken)
    {
        _db.Messages.Add(message);
        _pending.Add(message);
        return Task.CompletedTask;
    }

    public Task<Message?> FindMessageAsync(ConversationId conversation, MessageId id, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id && m.ConversationId == conversation, cancellationToken);

    public Task AddReportAsync(MessageReport report, CancellationToken cancellationToken)
    {
        _db.MessageReports.Add(report);
        _pending.Add(report);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyDictionary<ConversationId, MessageReport>> GetNewestReportsAsync(
        IReadOnlyCollection<ConversationId> supportThreads, CancellationToken cancellationToken)
    {
        if (supportThreads.Count == 0)
            return new Dictionary<ConversationId, MessageReport>();

        var ids = supportThreads.Select(c => c.Value).ToArray();
        var rows = await _db.MessageReports
            // order-free: one row per thread, folded into a dictionary and never read as a list (the SQL itself picks the newest).
            .FromSql(
                $"""
                 SELECT DISTINCT ON (support_thread_id) *
                 FROM conversations.message_reports
                 WHERE support_thread_id = ANY({ids})
                 ORDER BY support_thread_id, created_at DESC, id DESC
                 """)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.ToDictionary(r => r.SupportThreadId);
    }

    public async Task<IReadOnlyList<MessageReport>> GetReportsByAsync(PlatformActorId person, CancellationToken cancellationToken) =>
        await _db.MessageReports
            .AsNoTracking()
            .Where(r => r.ActorId == person)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<int> RemoveReportsByAsync(PlatformActorId person, CancellationToken cancellationToken) =>
        _db.MessageReports.Where(r => r.ActorId == person).ExecuteDeleteAsync(cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        // The outbox interceptor drains the aggregates' events into OutboxMessage rows DURING SaveChanges and clears them off
        // the aggregates. When the save then loses the race on the pair, those rows stay in the tracker as Added — and the retry's
        // successful save would write a phantom ConversationStarted and MessageSent for things that never existed. So the added
        // entries are snapshotted here, while the tracker holds only the caller's own work, and exactly the DELTA is detached on
        // failure. Detaching every added entry instead would be wrong in a way nothing reports: the context is scoped, and in
        // Blazor Server one scope is the whole circuit, so it would throw away another component's pending events.
        var before = new HashSet<object>(
            _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity),
            ReferenceEqualityComparer.Instance);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            _pending.Clear();
        }
        catch (DbUpdateException ex) when (IsPairViolation(ex) || IsWelcomeViolation(ex))
        {
            foreach (var entry in _db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added && !before.Contains(e.Entity))
                         .ToList())
            {
                entry.State = EntityState.Detached;
            }

            // And what the caller itself added: the conversation and the message of the lost first send are discarded too.
            foreach (var entity in _pending)
                _db.Entry(entity).State = EntityState.Detached;
            _pending.Clear();

            if (IsWelcomeViolation(ex))
                throw new WelcomeAlreadyPostedException();
            throw new ConversationPairAlreadyExistsException();
        }
    }

    public Task<bool> HasMessageOfKindAsync(ConversationId id, MessageKind kind, CancellationToken cancellationToken) =>
        _db.Messages.AnyAsync(m => m.ConversationId == id && m.Kind == kind, cancellationToken);

    private static bool IsPairViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: UniqueViolation } pg
        && pg.ConstraintName == ConversationsDbContext.PairIndexName;

    private static bool IsWelcomeViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: UniqueViolation } pg
        && pg.ConstraintName == ConversationsDbContext.WelcomeIndexName;
}
