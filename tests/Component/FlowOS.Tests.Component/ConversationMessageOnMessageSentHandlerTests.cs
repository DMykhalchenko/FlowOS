using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.LiveSignals;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7459 (A6) — a message was sent: the screens of the recipient, and of the sender's side, are told WHICH conversation changed and
// nothing else. Fed the event exactly as the outbox stores it, so a party the serialiser cannot round-trip shows here.
public sealed class ConversationMessageOnMessageSentHandlerTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private static readonly TenantId Studio = TenantId.New();
    private static readonly ConversationId Conversation = ConversationId.New();

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly List<(LiveSignalScope Scope, LiveSignal Signal)> _heard = [];

    private static readonly PlatformActorId Admin = PlatformActorId.New();

    private ConversationMessageOnMessageSentHandler Handler(ILiveSignals? signals = null) =>
        new(signals ?? _broker, new FixedAdmins(Admin), NullLogger<ConversationMessageOnMessageSentHandler>.Instance);

    private void Listen(LiveSignalScope scope) =>
        _broker.Subscribe(scope, s => { _heard.Add((scope, s)); return Task.CompletedTask; });

    private static readonly DateTimeOffset At = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static OutboxMessage Sent(
        PlatformActorId author, ConversationParty onBehalfOf, ConversationParty recipient, MessageKind kind = MessageKind.Regular) => OutboxMessage.For(
        null,
        typeof(MessageSent).FullName!,
        JsonSerializer.Serialize(new MessageSent(Conversation, MessageId.New(), author, onBehalfOf, recipient, At, Kind: kind)),
        At);

    // D52-X60: no signal for the founder's welcome, so the unread count it adds rings no sound; an ordinary message of the founder, in the same
    // run, signals the person and the founder — so the silence is the welcome's, not the handler's.
    [Theory]
    [InlineData(MessageKind.WelcomeStudent)]
    [InlineData(MessageKind.WelcomeTeaching)]
    public async Task TheFoundersWelcome_SignalsNobody_WhileAnOrdinaryMessageOfTheFounderDoes(MessageKind welcome)
    {
        Listen(LiveSignalScope.ForActor(Student));
        Listen(LiveSignalScope.ForActor(Teacher));

        await Handler().HandleAsync(Sent(Teacher, ConversationParty.Platform, ConversationParty.Person(Student), welcome), default);
        Assert.Empty(_heard);

        await Handler().HandleAsync(Sent(Teacher, ConversationParty.Platform, ConversationParty.Person(Student)), default);
        Assert.Equal(2, _heard.Count);
    }

    [Fact]
    public void ItReadsTheEventThatSaysAMessageWasSent() =>
        Assert.Equal("FlowOS.Modules.Conversations.Domain.Events.MessageSent", Handler().EventType);

    // DEC-425: the platform is no actor to signal — no scope is made from its constant id; the person or the space's team on the other side is told.
    [Fact]
    public async Task ToThePlatform_TheSenderIsSignalled_AndNoScopeIsMadeOfThePlatformId()
    {
        var platformScope = LiveSignalScope.ForActor(new PlatformActorId(ConversationParty.PlatformId));
        Listen(platformScope);
        Listen(LiveSignalScope.ForActor(Student));

        await Handler().HandleAsync(Sent(Student, ConversationParty.Person(Student), ConversationParty.Platform), default);

        Assert.Single(_heard);
        Assert.Equal(LiveSignalScope.ForActor(Student), _heard[0].Scope);
        Assert.DoesNotContain(_heard, h => h.Scope == platformScope);
    }

    [Fact]
    public async Task FromThePlatformToASpace_TheAdministratorsAreSignalled_AndNoScopeIsMadeOfThePlatformId()
    {
        var platformScope = LiveSignalScope.ForActor(new PlatformActorId(ConversationParty.PlatformId));
        Listen(platformScope);
        Listen(LiveSignalScope.ForActor(Admin));

        await Handler().HandleAsync(Sent(Teacher, ConversationParty.Platform, ConversationParty.Space(Studio)), default);

        Assert.Contains(_heard, h => h.Scope == LiveSignalScope.ForActor(Admin));
        Assert.DoesNotContain(_heard, h => h.Scope == platformScope);
    }

    [Fact]
    public async Task APersonToAPerson_SignalsTheRecipientAndTheSendersOwnScreens_WithOnlyTheConversationId()
    {
        Listen(LiveSignalScope.ForActor(Student));
        Listen(LiveSignalScope.ForActor(Teacher));

        await Handler().HandleAsync(Sent(Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);

        Assert.Equal(2, _heard.Count);
        Assert.All(_heard, h => Assert.Equal(new LiveSignal(LiveSignalKind.ConversationMessage, Conversation.Value), h.Signal));
        Assert.Contains(_heard, h => h.Scope == LiveSignalScope.ForActor(Student));
        Assert.Contains(_heard, h => h.Scope == LiveSignalScope.ForActor(Teacher));
    }

    // The recipient is a space: each owner's and administrator's own screen — never the tenant scope, which a student of the studio hears (#9427).
    [Fact]
    public async Task ToASpace_TheAdministratorsOwnScopesAreSignalled_NotTheTenantScope()
    {
        Listen(LiveSignalScope.ForTenant(Studio));
        Listen(LiveSignalScope.ForActor(Admin));

        await Handler().HandleAsync(Sent(Student, ConversationParty.Person(Student), ConversationParty.Space(Studio)), default);

        Assert.Contains(_heard, h => h.Scope == LiveSignalScope.ForActor(Admin));
        Assert.DoesNotContain(_heard, h => h.Scope == LiveSignalScope.ForTenant(Studio));
    }

    // A message written FOR a space: the other administrators see who wrote it arrive, and the student it was written to.
    [Fact]
    public async Task WrittenForASpace_TheAdministratorsAndTheStudentAreSignalled_NotTheTenantScope()
    {
        Listen(LiveSignalScope.ForTenant(Studio));
        Listen(LiveSignalScope.ForActor(Admin));
        Listen(LiveSignalScope.ForActor(Student));

        await Handler().HandleAsync(Sent(Teacher, ConversationParty.Space(Studio), ConversationParty.Person(Student)), default);

        Assert.Contains(_heard, h => h.Scope == LiveSignalScope.ForActor(Admin));
        Assert.Contains(_heard, h => h.Scope == LiveSignalScope.ForActor(Student));
        Assert.DoesNotContain(_heard, h => h.Scope == LiveSignalScope.ForTenant(Studio));
    }

    [Fact]
    public async Task EachScopeIsTold_OnlyOnce_WhenTheSenderIsAlsoOnBehalfOfThemselves()
    {
        Listen(LiveSignalScope.ForActor(Teacher));

        await Handler().HandleAsync(Sent(Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);

        Assert.Single(_heard, h => h.Scope == LiveSignalScope.ForActor(Teacher));
    }

    [Fact]
    public async Task APublisherThatFails_IsSwallowed_TheOutboxMessageIsNotPoisoned()
    {
        await Handler(new BrokenSignals()).HandleAsync(Sent(Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);
    }

    private sealed class BrokenSignals : ILiveSignals
    {
        public ValueTask PublishAsync(LiveSignalScope scope, LiveSignal signal, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom");

        public IDisposable Subscribe(LiveSignalScope scope, Func<LiveSignal, Task> onSignal) => throw new NotSupportedException();
    }

    [Fact]
    public async Task APayloadItCannotReadChangesNothing_AndDoesNotThrow()
    {
        await Handler().HandleAsync(OutboxMessage.For(null, typeof(MessageSent).FullName!, "null", DateTimeOffset.UtcNow), default);
        await Handler().HandleAsync(OutboxMessage.For(null, typeof(MessageSent).FullName!, "{not json", DateTimeOffset.UtcNow), default);

        Assert.Empty(_heard);
    }

    private sealed class FixedAdmins(PlatformActorId admin) : ISpaceAuthority
    {
        public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken) => Task.FromResult(actor == admin);

        public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PlatformActorId>>([admin]);

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TenantId>>([]);
    }
}
