// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// DEC-416 — the leader of a class writes as the space ONLY in the broadcast to the people booked on that class; nothing else of the space opens.
public sealed class ClassBroadcastAccessTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 14, 0, 0, TimeSpan.Zero);

    private readonly FakeConversationRepository _store = new();
    private readonly FakeTenantWriteBasis _tenant = new() { Linked = true };
    private readonly FakeSpaceAuthority _authority = new();
    private readonly FakeClassBroadcast _broadcast = new();
    private readonly TestTimeProvider _time = new(Now);

    private readonly PlatformActorId _leader = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly TenantId _studio = TenantId.New();
    private readonly Guid _class = Guid.NewGuid();

    private SendMessageHandler Handler() =>
        new(_store, new PartyAccess(_authority, _broadcast), new WriteBasisPolicy(new FakePlatformWriteBasis(), _tenant), _time);

    private SendMessageCommand Send(PlatformActorId author, PlatformActorId to, MessageContext? context) =>
        new(author, ConversationParty.Space(_studio), ConversationParty.Person(to), "Беремо килимки", context);

    private static async Task<string> KeyOfAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task TheLeaderOfTheClass_WritesAsTheSpace_ToAPersonBookedOnIt_AndIsTheAuthor()
    {
        _broadcast.Allow(_leader, _studio, _class, _student);

        await Handler().HandleAsync(Send(_leader, _student, new MessageContext("class", _class)), default);

        var message = Assert.Single(_store.StoredMessages);
        Assert.Equal(_leader, message.Author);
    }

    [Fact]
    public async Task TheLeader_WritingAsTheSpaceWithNoClassNamed_IsRefused()
    {
        _broadcast.Allow(_leader, _studio, _class, _student);

        var key = await KeyOfAsync(() => Handler().HandleAsync(Send(_leader, _student, null), default));

        Assert.Equal(DomainErrorCodes.Conversations.AuthorNotAuthorisedForSpace, key);
        Assert.Empty(_store.StoredMessages);
    }

    [Fact]
    public async Task TheLeader_NamingAnotherClass_OrWritingToAPersonNotBookedOnThisOne_IsRefused()
    {
        _broadcast.Allow(_leader, _studio, _class, _student);

        var otherClass = await KeyOfAsync(() => Handler().HandleAsync(Send(_leader, _student, new MessageContext("class", Guid.NewGuid())), default));
        var otherPerson = await KeyOfAsync(
            () => Handler().HandleAsync(Send(_leader, PlatformActorId.New(), new MessageContext("class", _class)), default));

        Assert.Equal(DomainErrorCodes.Conversations.AuthorNotAuthorisedForSpace, otherClass);
        Assert.Equal(DomainErrorCodes.Conversations.AuthorNotAuthorisedForSpace, otherPerson);
    }

    [Fact]
    public async Task ABookedStudent_NamingTheClass_IsRefused_BecauseOnlyTheLeaderIsGranted()
    {
        _broadcast.Allow(_leader, _studio, _class, _student);

        var key = await KeyOfAsync(
            () => Handler().HandleAsync(Send(_student, PlatformActorId.New(), new MessageContext("class", _class)), default));

        Assert.Equal(DomainErrorCodes.Conversations.AuthorNotAuthorisedForSpace, key);
    }

    [Fact]
    public async Task TheGrant_IsNotAnAdminsRight_TheLeaderStillCannotReadOrActForTheSpaceElsewhere()
    {
        _broadcast.Allow(_leader, _studio, _class, _student);
        var access = new PartyAccess(_authority, _broadcast);

        var key = await KeyOfAsync(() => access.EnsureMayActAsAsync(_leader, ConversationParty.Space(_studio), default));

        Assert.Equal(DomainErrorCodes.Conversations.AuthorNotAuthorisedForSpace, key);
    }

    [Fact]
    public async Task AnOwnerOrAdministrator_IsUnchanged_WithOrWithoutAClass()
    {
        var admin = PlatformActorId.New();
        _authority.Allow(admin, _studio);

        await Handler().HandleAsync(Send(admin, _student, null), default);
        await Handler().HandleAsync(Send(admin, _student, new MessageContext("class", _class)), default);

        Assert.Equal(2, _store.StoredMessages.Count);
    }

    private sealed class FakeClassBroadcast : IClassBroadcastAuthority
    {
        private readonly HashSet<(Guid, Guid, Guid, Guid)> _granted = [];

        public void Allow(PlatformActorId actor, TenantId space, Guid classId, PlatformActorId recipient) =>
            _granted.Add((actor.Value, space.Value, classId, recipient.Value));

        public Task<bool> MayBroadcastAsync(
            PlatformActorId actor, TenantId space, Guid classId, PlatformActorId recipient, CancellationToken cancellationToken) =>
            Task.FromResult(_granted.Contains((actor.Value, space.Value, classId, recipient.Value)));
    }
}
