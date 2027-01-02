using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Conversations.Application;

internal sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakePlatformWriteBasis : IPlatformWriteBasis
{
    public ChannelState State { get; set; } = ChannelState.None;

    public int Calls { get; private set; }

    public Task<ChannelState> GetAsync(PlatformActorId a, PlatformActorId b, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(State);
    }
}

internal sealed class FakeTenantWriteBasis : ITenantWriteBasis
{
    public bool Linked { get; set; }

    public int Calls { get; private set; }

    public Task<bool> IsLinkedClientAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Linked);
    }
}

internal sealed class FakeSpaceAuthority : ISpaceAuthority
{
    private readonly HashSet<(Guid Actor, Guid Space)> _admins = [];

    public void Allow(PlatformActorId actor, TenantId space) => _admins.Add((actor.Value, space.Value));

    public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken) =>
        Task.FromResult(_admins.Contains((actor.Value, space.Value)));

    public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PlatformActorId>>(
            [.. _admins.Where(a => a.Space == space.Value).Select(a => new PlatformActorId(a.Actor))]);

    public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TenantId>>([.. _admins.Where(a => a.Actor == actor.Value).Select(a => new TenantId(a.Space))]);
}

// In-memory store with the same promises as the real one: reading is by participant, and a first send that loses the race on the
// pair raises ConversationPairAlreadyExistsException after discarding what it added.
internal sealed class FakeConversationRepository : IConversationRepository
{
    private readonly List<Conversation> _conversations = [];
    private readonly List<Message> _messages = [];
    private readonly List<Conversation> _pendingConversations = [];
    private readonly List<Message> _pendingMessages = [];
    private readonly List<MessageReport> _reports = [];
    private readonly List<MessageReport> _pendingReports = [];

    /// <summary>When set, the NEXT save stores this conversation as the winner of the race and refuses the pending pair.</summary>
    public Conversation? WinnerOfTheNextRace { get; set; }

    /// <summary>When set, the NEXT save stores this welcome first, as another delivery that won the race, and refuses the pending one on the «index».</summary>
    public Message? WelcomeWinnerOfTheNextSave { get; set; }

    public int SaveCalls { get; private set; }

    public IReadOnlyList<Conversation> StoredConversations => _conversations;

    public IReadOnlyList<Message> StoredMessages => _messages;

    public IReadOnlyList<MessageReport> StoredReports => _reports;

    public Task<Conversation?> FindByPairAsync(ConversationParty one, ConversationParty other, CancellationToken cancellationToken) =>
        Task.FromResult(_conversations.FirstOrDefault(c => c.Includes(one) && c.Includes(other)));

    public Task<Conversation?> FindForParticipantAsync(ConversationId id, ConversationParty participant, CancellationToken cancellationToken) =>
        Task.FromResult(_conversations.FirstOrDefault(c => c.Id == id && c.Includes(participant)));

    public Task<IReadOnlyList<Conversation>> ListForParticipantAsync(ConversationParty participant, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Conversation>>(_conversations
            .Where(c => c.Includes(participant))
            .OrderByDescending(c => c.LastMessageAt ?? c.StartedAt)
            .Skip(skip)
            .Take(take)
            .ToList());

    public Task<IReadOnlyList<Conversation>> ListSupportAsync(int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Conversation>>(_conversations
            .Where(c => c.IsSupport && _messages.Any(m => m.ConversationId == c.Id && m.Kind == MessageKind.Regular))
            .OrderByDescending(c => c.LastMessageAt ?? c.StartedAt)
            .Take(take)
            .ToList());

    public Task<Conversation?> FindSupportAsync(ConversationId id, CancellationToken cancellationToken) =>
        Task.FromResult(_conversations.FirstOrDefault(c => c.Id == id && c.IsSupport));

    public Task<IReadOnlySet<ConversationId>> GetPlatformWrittenAsync(IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<ConversationId>>(_messages
            .Where(m => conversations.Contains(m.ConversationId) && m.OnBehalfOf.IsPlatform && m.Kind == MessageKind.Regular)
            .Select(m => m.ConversationId)
            .ToHashSet());

    public Task<IReadOnlyList<Message>> GetMessagesAsync(ConversationId id, MessageCursor? before, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Message>>(_messages
            .Where(m => m.ConversationId == id
                        && (before is null
                            || m.SentAt < before.Value.SentAt
                            || (m.SentAt == before.Value.SentAt && m.Id.Value.CompareTo(before.Value.Id.Value) < 0)))
            .OrderByDescending(m => m.SentAt)
            .ThenByDescending(m => m.Id.Value)
            .Take(take)
            .ToList());

    public Task<IReadOnlyList<MessageCursor>> SearchMessagesAsync(ConversationId id, string text, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MessageCursor>>(_messages
            .Where(m => m.ConversationId == id && !m.IsRedacted && m.Text.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(m => m.SentAt)
            .ThenByDescending(m => m.Id.Value)
            .Take(take)
            .Select(m => new MessageCursor(m.SentAt, m.Id))
            .ToList());

    public Task<IReadOnlyDictionary<ConversationId, Message>> GetLastMessagesAsync(
        IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
        Task.FromResult(Last(conversations, _ => true));

    public Task<IReadOnlyDictionary<ConversationId, Message>> GetLastExchangedMessagesAsync(
        IReadOnlyCollection<ConversationId> conversations, CancellationToken cancellationToken) =>
        Task.FromResult(Last(conversations, m => m.Kind == MessageKind.Regular));

    private IReadOnlyDictionary<ConversationId, Message> Last(IReadOnlyCollection<ConversationId> conversations, Func<Message, bool> keep) =>
        conversations
            .Select(id => _messages.Where(m => m.ConversationId == id && keep(m)).OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id.Value).FirstOrDefault())
            .Where(m => m is not null)
            .ToDictionary(m => m!.ConversationId, m => m!);

    public Task<IReadOnlyDictionary<ConversationId, int>> CountUnreadAsync(
        ConversationParty reader,
        IReadOnlyCollection<ConversationId> conversations,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<ConversationId, int>();
        foreach (var id in conversations)
        {
            var conversation = _conversations.First(c => c.Id == id);
            var mark = conversation.ReadUpTo(reader);
            var count = _messages.Count(m => m.ConversationId == id && m.OnBehalfOf != reader && (mark is null || m.SentAt > mark));
            if (count > 0)
                result[id] = count;
        }

        return Task.FromResult<IReadOnlyDictionary<ConversationId, int>>(result);
    }

    public Task<int> RedactMessagesOnBehalfOfAsync(ConversationParty party, CancellationToken cancellationToken)
    {
        var changed = 0;
        foreach (var m in _messages.Where(m => m.OnBehalfOf == party && !m.IsRedacted))
        {
            m.Redact();
            changed++;
        }

        return Task.FromResult(changed);
    }

    public Task<IReadOnlyList<Message>> GetMessagesByAuthorAsync(PlatformActorId author, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Message>>(_messages
            .Where(m => m.Author == author)
            .OrderBy(m => m.SentAt)
            .ThenBy(m => m.Id.Value)
            .Skip(skip)
            .Take(take)
            .ToList());

    public Task<bool> HasMessageOfKindAsync(ConversationId id, MessageKind kind, CancellationToken cancellationToken) =>
        Task.FromResult(_messages.Any(m => m.ConversationId == id && m.Kind == kind));

    public Task<Message?> FindMessageAsync(ConversationId conversation, MessageId id, CancellationToken cancellationToken) =>
        Task.FromResult(_messages.FirstOrDefault(m => m.Id == id && m.ConversationId == conversation));

    public Task AddReportAsync(MessageReport report, CancellationToken cancellationToken)
    {
        _pendingReports.Add(report);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<ConversationId, MessageReport>> GetNewestReportsAsync(IReadOnlyCollection<ConversationId> supportThreads, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<ConversationId, MessageReport>>(_reports
            .Where(r => supportThreads.Contains(r.SupportThreadId))
            .GroupBy(r => r.SupportThreadId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id.Value).First()));

    public Task<IReadOnlyList<MessageReport>> GetReportsByAsync(PlatformActorId person, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MessageReport>>([.. _reports.Where(r => r.ActorId == person).OrderBy(r => r.CreatedAt)]);

    public Task<int> RemoveReportsByAsync(PlatformActorId person, CancellationToken cancellationToken) =>
        Task.FromResult(_reports.RemoveAll(r => r.ActorId == person));

    public Task AddAsync(Conversation conversation, CancellationToken cancellationToken)
    {
        _pendingConversations.Add(conversation);
        return Task.CompletedTask;
    }

    public Task AddMessageAsync(Message message, CancellationToken cancellationToken)
    {
        _pendingMessages.Add(message);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCalls++;

        if (WinnerOfTheNextRace is { } winner)
        {
            WinnerOfTheNextRace = null;
            _conversations.Add(winner);
            _pendingConversations.Clear();
            _pendingMessages.Clear();
            _pendingReports.Clear();
            throw new ConversationPairAlreadyExistsException();
        }

        if (WelcomeWinnerOfTheNextSave is { } welcome)
        {
            WelcomeWinnerOfTheNextSave = null;
            _messages.Add(welcome);
        }

        // The unique index of the table, one welcome of each kind per thread: the whole save is refused, as the database refuses it.
        if (_pendingMessages.Any(p => p.Kind.IsWelcome() && _messages.Any(m => m.ConversationId == p.ConversationId && m.Kind == p.Kind)))
        {
            _pendingConversations.Clear();
            _pendingMessages.Clear();
            throw new WelcomeAlreadyPostedException();
        }

        _conversations.AddRange(_pendingConversations);
        _messages.AddRange(_pendingMessages);
        _reports.AddRange(_pendingReports);
        _pendingReports.Clear();
        _pendingConversations.Clear();
        _pendingMessages.Clear();
        return Task.CompletedTask;
    }

    public void Seed(Conversation conversation) => _conversations.Add(conversation);
}

internal sealed class FakeUserMessageTemplateRepository : IUserMessageTemplateRepository
{
    private readonly List<UserMessageTemplate> _stored = [];

    public IReadOnlyList<UserMessageTemplate> Stored => _stored;

    /// <summary>When set, the next save fails the way the database's unique (owner, title) index would.</summary>
    public bool FailNextSaveWithTitleTaken { get; set; }

    public Task<UserMessageTemplate?> FindAsync(UserMessageTemplateId id, ConversationParty owner, CancellationToken cancellationToken) =>
        Task.FromResult(_stored.FirstOrDefault(t => t.Id == id && t.Owner == owner));

    public Task<IReadOnlyList<UserMessageTemplate>> ListAsync(ConversationParty owner, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UserMessageTemplate>>([.. _stored.Where(t => t.Owner == owner).OrderBy(t => t.TitleKey)]);

    public Task<int> CountAsync(ConversationParty owner, CancellationToken cancellationToken) =>
        Task.FromResult(_stored.Count(t => t.Owner == owner));

    public Task<bool> TitleTakenAsync(ConversationParty owner, string titleKey, UserMessageTemplateId? exceptId, CancellationToken cancellationToken) =>
        Task.FromResult(_stored.Any(t => t.Owner == owner && t.TitleKey == titleKey && (exceptId is null || t.Id != exceptId.Value)));

    public Task AddAsync(UserMessageTemplate template, CancellationToken cancellationToken)
    {
        _stored.Add(template);
        return Task.CompletedTask;
    }

    public void Remove(UserMessageTemplate template) => _stored.Remove(template);

    public Task RemoveAllOfAsync(ConversationParty owner, CancellationToken cancellationToken)
    {
        _stored.RemoveAll(t => t.Owner == owner);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (!FailNextSaveWithTitleTaken)
            return Task.CompletedTask;

        FailNextSaveWithTitleTaken = false;
        throw new TemplateTitleAlreadyTakenException();
    }
}
