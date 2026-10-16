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
}

// In-memory store with the same promises as the real one: reading is by participant, and a first send that loses the race on the
// pair raises ConversationPairAlreadyExistsException after discarding what it added.
internal sealed class FakeConversationRepository : IConversationRepository
{
    private readonly List<Conversation> _conversations = [];
    private readonly List<Message> _messages = [];
    private readonly List<Conversation> _pendingConversations = [];
    private readonly List<Message> _pendingMessages = [];

    /// <summary>When set, the NEXT save stores this conversation as the winner of the race and refuses the pending pair.</summary>
    public Conversation? WinnerOfTheNextRace { get; set; }

    public int SaveCalls { get; private set; }

    public IReadOnlyList<Conversation> StoredConversations => _conversations;

    public IReadOnlyList<Message> StoredMessages => _messages;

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

    public Task<IReadOnlyList<Message>> GetMessagesAsync(ConversationId id, DateTimeOffset? before, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Message>>(_messages
            .Where(m => m.ConversationId == id && (before is null || m.SentAt < before))
            .OrderByDescending(m => m.SentAt)
            .Take(take)
            .ToList());

    public Task<int> CountUnreadAsync(ConversationId id, ConversationParty reader, DateTimeOffset? readUpTo, CancellationToken cancellationToken) =>
        Task.FromResult(_messages.Count(m => m.ConversationId == id
                                             && m.OnBehalfOf != reader
                                             && (readUpTo is null || m.SentAt > readUpTo)));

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
            throw new ConversationPairAlreadyExistsException();
        }

        _conversations.AddRange(_pendingConversations);
        _messages.AddRange(_pendingMessages);
        _pendingConversations.Clear();
        _pendingMessages.Clear();
        return Task.CompletedTask;
    }

    public void Seed(Conversation conversation) => _conversations.Add(conversation);
}
