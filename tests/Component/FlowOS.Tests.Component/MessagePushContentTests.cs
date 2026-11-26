// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Notifications;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X30 (#11384, owner 2026-11-24) — what a message's web push shows: the sender as the title («Марія · Простір Дихання» when a space writes) and the start of the text as the line, read from the
// conversation's read model because the event never has the text. Where it cannot say it answers null and the push goes by its template.
public sealed class MessagePushContentTests
{
    private static readonly PlatformActorId Maria = PlatformActorId.New();
    private static readonly PlatformActorId Olena = PlatformActorId.New();
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset At = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private readonly IConversationRepository _conversations = Substitute.For<IConversationRepository>();
    private readonly ISupportOperatorNameReader _operators = Substitute.For<ISupportOperatorNameReader>();

    private MessagePushContent Content(string? mariaName = "Марія Бондар", string? spaceName = "Простір Дихання")
    {
        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(Maria, Arg.Any<CancellationToken>())
            .Returns(mariaName is null ? null : new StudentProfileDto(Guid.NewGuid(), Maria.Value, mariaName, "Active", [], false, null, At));

        var tenants = Substitute.For<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
        tenants.FindAsync(Studio, Arg.Any<CancellationToken>()).Returns(spaceName is null ? null : TenantNamed(spaceName));

        var services = new ServiceCollection()
            .AddSingleton(_conversations)
            .AddSingleton(students)
            .AddSingleton(Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>())
            .AddSingleton(tenants)
            .AddSingleton(_operators)
            .BuildServiceProvider();
        return new MessagePushContent(services, NullLogger<MessagePushContent>.Instance);
    }

    private static FlowOS.Modules.Platform.Domain.Tenants.Tenant TenantNamed(string name) =>
        FlowOS.Modules.Platform.Domain.Tenants.Tenant.Create(Studio, name, "prostir-dykhannia");

    private (MessageSent Sent, Message Message) Written(string? text, ConversationParty onBehalfOf, ConversationParty recipient, bool redacted = false)
    {
        var conversation = Conversation.Start(onBehalfOf, recipient, At);
        var message = conversation.Send(Maria, onBehalfOf, text, WriteBasis.Platform, At);
        if (redacted)
            message.Redact();
        _conversations.GetMessagesAsync(conversation.Id, null, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Message>>([message]));
        return (new MessageSent(conversation.Id, message.Id, Maria, onBehalfOf, recipient, At), message);
    }

    // DEC-425 (D52-X28): a message the platform writes is titled by the operator's FIRST name and the platform's name, never a surname or an id.
    private MessageSent WrittenByTheOperator(string text, ConversationParty recipient)
    {
        var conversation = Conversation.Start(ConversationParty.Platform, recipient, At);
        var message = conversation.Send(Maria, ConversationParty.Platform, text, WriteBasis.Support, At);
        _conversations.GetMessagesAsync(conversation.Id, null, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Message>>([message]));
        return new MessageSent(conversation.Id, message.Id, Maria, ConversationParty.Platform, recipient, At);
    }

    [Fact]
    public async Task AMessageFromThePlatform_IsTitledByTheOperatorsFirstNameAndThePlatform_NeverTheSurname()
    {
        _operators.ReadFirstNameAsync(Maria, Arg.Any<CancellationToken>()).Returns(Task.FromResult<string?>("Марія"));
        var sent = WrittenByTheOperator("Ми виправили оплату", ConversationParty.Space(Studio));

        var text = await Content(mariaName: "Марія Бондар").ForMessageAsync(sent, default);

        Assert.Equal(new MessagePushText("Марія · Підтримка FlowOS", "Ми виправили оплату"), text);
    }

    [Fact]
    public async Task AMessageFromThePlatform_WithAnOperatorWhoHasNoName_IsTitledByThePlatformAlone()
    {
        _operators.ReadFirstNameAsync(Maria, Arg.Any<CancellationToken>()).Returns(Task.FromResult<string?>(null));
        var sent = WrittenByTheOperator("Ми виправили оплату", ConversationParty.Person(Olena));

        var text = await Content().ForMessageAsync(sent, default);

        Assert.Equal(new MessagePushText("Підтримка FlowOS", "Ми виправили оплату"), text);
    }

    [Fact]
    public async Task APersonWritingForThemselves_IsTheTitle_AndTheTextTheLine()
    {
        var (sent, _) = Written("Завтра о 19:00 зал відкритий", ConversationParty.Person(Maria), ConversationParty.Person(Olena));

        var text = await Content().ForMessageAsync(sent, default);

        Assert.Equal(new MessagePushText("Марія Бондар", "Завтра о 19:00 зал відкритий"), text);
    }

    [Fact]
    public async Task WhenASpaceWrites_TheTitleNamesThePersonAndTheSpace()
    {
        var (sent, _) = Written("Привіт", ConversationParty.Space(Studio), ConversationParty.Person(Olena));

        var text = await Content().ForMessageAsync(sent, default);

        Assert.Equal("Марія Бондар · Простір Дихання", text?.Title);
    }

    [Fact]
    public async Task ARedactedMessage_HasNothingToShow()
    {
        var (sent, _) = Written("секрет", ConversationParty.Person(Maria), ConversationParty.Person(Olena), redacted: true);

        Assert.Null(await Content().ForMessageAsync(sent, default));
    }

    [Fact]
    public async Task ASenderWithNoName_GetsNoCustomLine_ThePushGoesByItsTemplate()
    {
        var (sent, _) = Written("Привіт", ConversationParty.Person(Maria), ConversationParty.Person(Olena));

        Assert.Null(await Content(mariaName: null).ForMessageAsync(sent, default));
    }

    [Fact]
    public async Task AMessageNoLongerAmongTheNewest_IsNotFound_AndTheAnswerIsNull()
    {
        var (sent, _) = Written("Привіт", ConversationParty.Person(Maria), ConversationParty.Person(Olena));
        _conversations.GetMessagesAsync(sent.ConversationId, null, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Message>>([]));

        Assert.Null(await Content().ForMessageAsync(sent, default));
    }

    [Fact]
    public async Task AFailedRead_IsNotAFailedPush_TheAnswerIsNull()
    {
        var (sent, _) = Written("Привіт", ConversationParty.Person(Maria), ConversationParty.Person(Olena));
        _conversations.GetMessagesAsync(sent.ConversationId, null, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<Message>>(_ => throw new InvalidOperationException("database is down"));

        Assert.Null(await Content().ForMessageAsync(sent, default));
    }

    [Theory]
    [InlineData("Привіт", "Привіт")]
    [InlineData("  Привіт,\n\n  як   справи?  ", "Привіт, як справи?")]
    public void TheLineIsOnOneLine_WithSingleSpaces(string text, string expected) =>
        Assert.Equal(expected, MessagePushContent.Excerpt(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n ")]
    public void ATextWithNothingInIt_HasNoLine(string? text) => Assert.Null(MessagePushContent.Excerpt(text));

    [Fact]
    public void ALongText_IsCutAtAWordWithinTheLimit_AndEndsWithAnEllipsis()
    {
        var text = string.Join(' ', Enumerable.Repeat("слово", 60));

        var line = MessagePushContent.Excerpt(text)!;

        Assert.True(line.Length <= MessagePushContent.MaxBodyLength, line.Length.ToString());
        Assert.EndsWith("…", line);
        Assert.DoesNotContain("слов…", line);
    }

    [Fact]
    public void AOneVeryLongWord_IsCutWhereItStands()
    {
        var line = MessagePushContent.Excerpt(new string('а', 400))!;

        Assert.Equal(MessagePushContent.MaxBodyLength, line.Length);
        Assert.EndsWith("…", line);
    }

    [Fact]
    public void ATextOfExactlyTheLimit_IsNotCut() =>
        Assert.Equal(new string('б', MessagePushContent.MaxBodyLength), MessagePushContent.Excerpt(new string('б', MessagePushContent.MaxBodyLength)));
    // D52-X30 (#11384): the bell hides the templates of messages by KEY, so a handler that pushes a message under a new key and forgets the list would put messages back in the bell. Every key a message
    // handler requests is in the list, and an event of the bell is not.
    [Fact]
    public void EveryTemplateKeyAMessageHandlerRequests_StaysOutOfTheBell_AndAnEventDoesNot()
    {
        Assert.All(
            new[] { ConversationMessagePushHandler.Key, TeamMentionPushHandler.Key, TeamMessagePushHandler.Key },
            key => Assert.True(FlowOS.Modules.Notifications.Domain.Taxonomy.NotificationTaxonomy.StaysOutOfTheBell(key), key));
        Assert.False(FlowOS.Modules.Notifications.Domain.Taxonomy.NotificationTaxonomy.StaysOutOfTheBell("booking.confirmed"));
        Assert.False(FlowOS.Modules.Notifications.Domain.Taxonomy.NotificationTaxonomy.StaysOutOfTheBell("conversations.message_received ".TrimEnd() + "x"));
    }
}
