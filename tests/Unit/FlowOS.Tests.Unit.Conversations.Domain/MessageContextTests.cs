using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// #7865 / D24-C1 — a message can carry what it is about (a kind and an id). Conversations stores it and never resolves it.
public sealed class MessageContextTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void AValidContext_KeepsItsKindAndId()
    {
        var id = Guid.NewGuid();

        var context = new MessageContext("class", id);

        Assert.Equal("class", context.Kind);
        Assert.Equal(id, context.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Class")]
    [InlineData("1class")]
    [InlineData("class card")]
    [InlineData("class-card")]
    [InlineData("клас")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456")]
    public void AMalformedKind_IsRefused(string kind) =>
        Assert.Equal("conversations.context_invalid", KeyOf(() => _ = new MessageContext(kind, Guid.NewGuid())));

    [Fact]
    public void ANullKind_AndAnEmptyId_AreRefused()
    {
        Assert.Equal("conversations.context_invalid", KeyOf(() => _ = new MessageContext(null!, Guid.NewGuid())));
        Assert.Equal("conversations.context_invalid", KeyOf(() => _ = new MessageContext("class", Guid.Empty)));
    }

    [Fact]
    public void TheLongestKind_IsAccepted() =>
        Assert.Equal(MessageContext.MaxKindLength, new MessageContext(new string('a', MessageContext.MaxKindLength), Guid.NewGuid()).Kind.Length);

    [Fact]
    public void AMessageSentWithAContext_CarriesItAndSoDoesItsEvent()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        var context = new MessageContext("class", Guid.NewGuid());

        var message = conversation.Send(_teacher, Teacher, "See you at the class", WriteBasis.Platform, Now, context);

        Assert.Equal(context, message.Context);
        Assert.Equal("class", message.ContextKind);
        Assert.Equal(context.Id, message.ContextId);
        Assert.Equal(context, Assert.Single(message.DomainEvents.OfType<MessageSent>()).Context);
    }

    [Fact]
    public void AMessageWithoutAContext_IsUnchanged()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);

        var message = conversation.Send(_teacher, Teacher, "Hello", WriteBasis.Platform, Now);

        Assert.Null(message.Context);
        Assert.Null(message.ContextKind);
        Assert.Null(message.ContextId);
        Assert.Null(Assert.Single(message.DomainEvents.OfType<MessageSent>()).Context);
    }

    [Fact]
    public void RedactingAMessage_TakesItsContextAwayWithTheText()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        var message = conversation.Send(_teacher, Teacher, "Hello", WriteBasis.Platform, Now, new MessageContext("class", Guid.NewGuid()));

        message.Redact();
        message.Redact();

        Assert.Null(message.Context);
        Assert.True(message.IsRedacted);
        Assert.Equal(string.Empty, message.Text);
    }

    // The outbox stores the event as JSON and the export reads it back. The context must survive the round trip, and an event
    // written before the field existed must still deserialise (it reads as null).
    [Fact]
    public void TheEvent_SurvivesTheJsonRoundTrip_WithItsContext()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        var context = new MessageContext("class", Guid.NewGuid());
        var sent = Assert.Single(conversation.Send(_teacher, Teacher, "Hello", WriteBasis.Platform, Now, context).DomainEvents.OfType<MessageSent>());

        var back = JsonSerializer.Deserialize<MessageSent>(JsonSerializer.Serialize(sent))!;

        Assert.Equal(sent, back);
        Assert.Equal(context, back.Context);
    }

    [Fact]
    public void AnEventWrittenBeforeTheField_StillDeserialises_WithNoContext()
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        var sent = Assert.Single(conversation.Send(_teacher, Teacher, "Hello", WriteBasis.Platform, Now).DomainEvents.OfType<MessageSent>());
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(sent));
        var old = JsonSerializer.Serialize(
            document.RootElement.EnumerateObject().Where(p => p.Name != nameof(MessageSent.Context)).ToDictionary(p => p.Name, p => p.Value));

        var back = JsonSerializer.Deserialize<MessageSent>(old)!;

        Assert.Null(back.Context);
        Assert.Equal(sent.MessageId, back.MessageId);
    }

    [Fact]
    public void TryCreate_FollowsTheSameRule_WithoutThrowing()
    {
        Assert.True(MessageContext.TryCreate("class", Guid.NewGuid(), out var ok));
        Assert.Equal("class", ok.Kind);
        Assert.False(MessageContext.TryCreate("Class!", Guid.NewGuid(), out _));
        Assert.False(MessageContext.TryCreate(null, Guid.NewGuid(), out _));
        Assert.False(MessageContext.TryCreate("class", Guid.Empty, out _));
    }

    // The drain reads rows it did not write, and a row it cannot read is retried and then poisoned for every other consumer too.
    // A payload whose context is not valid is an event with no context, not an exception.
    [Theory]
    [InlineData("""{"Kind":"Class!","Id":"11111111-1111-1111-1111-111111111111"}""")]
    [InlineData("""{"Kind":"class","Id":"not-a-guid"}""")]
    [InlineData("""{"Kind":"class","Id":"00000000-0000-0000-0000-000000000000"}""")]
    [InlineData("""{"Kind":7,"Id":"11111111-1111-1111-1111-111111111111"}""")]
    [InlineData("""{"Id":"11111111-1111-1111-1111-111111111111"}""")]
    [InlineData("\"a string\"")]
    [InlineData("null")]
    public void AnEventWhoseStoredContextIsNotValid_StillDeserialises_WithNoContext(string storedContext)
    {
        var conversation = Conversation.Start(Teacher, Student, Now);
        var sent = Assert.Single(conversation.Send(_teacher, Teacher, "Hello", WriteBasis.Platform, Now, new MessageContext("class", Guid.NewGuid())).DomainEvents.OfType<MessageSent>());
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(sent));
        var json = JsonSerializer.Serialize(document.RootElement.EnumerateObject().Where(p => p.Name != nameof(MessageSent.Context)).ToDictionary(p => p.Name, p => p.Value));
        json = json[..^1] + $",\"Context\":{storedContext}}}";

        var back = JsonSerializer.Deserialize<MessageSent>(json)!;

        Assert.Null(back.Context);
        Assert.Equal(sent.MessageId, back.MessageId);
    }

    [Fact]
    public void AStoredContextThatIsNotValid_IsNotReadBackAsOne()
    {
        // The deserialiser goes through the validating constructor: a hand-edited payload cannot smuggle in a malformed kind.
        var json = $$"""{"Kind":"Class!","Id":"{{Guid.NewGuid()}}"}""";

        Assert.Throws<InvalidOperationException>(() => JsonSerializer.Deserialize<MessageContext>(json));
    }
}
